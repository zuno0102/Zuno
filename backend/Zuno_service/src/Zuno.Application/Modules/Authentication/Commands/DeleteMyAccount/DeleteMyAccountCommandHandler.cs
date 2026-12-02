using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.Authentication.Commands.DeleteMyAccount;

/// <summary>
/// Deletes the signed-in account by anonymising it, as the privacy policy promises.
/// </summary>
/// <remarks>
/// <para>
/// Refused first while it would leave someone else stuck: a business with open bookings or wages
/// still to settle, a customer with a booking in progress, a worker on an upcoming job or with wages
/// not settled. The message names what to finish.
/// </para>
/// <para>
/// The user row itself is kept, never soft-deleted: bookings, payments and ratings point at it, and
/// they are records the law says to keep. Everything that identifies the person goes instead: name,
/// email, mobile (so the same email and mobile can sign up again), photo, password, addresses no
/// record needs, payout details, notifications. Sign-in stops at once (inactive, sessions revoked),
/// and a business's services, vacancies and Rent/Marketplace listings go offline.
/// </para>
/// </remarks>
public class DeleteMyAccountCommandHandler(
    ICurrentUserService currentUser,
    IApplicationDbContext dbContext,
    IPasswordHasher passwordHasher,
    IDateTimeProvider clock,
    IAreaListings areaListings,
    ILogger<DeleteMyAccountCommandHandler> logger) : IRequestHandler<DeleteMyAccountCommand>
{
    public const string DeletedFirstName = "Deleted";

    public const string DeletedLastName = "user";

    public const string DeletedBusinessName = "Deleted business";

    /// <summary>The placeholder email a deleted account keeps: unique, and unreachable by design.</summary>
    public static string TombstoneEmail(Guid userId) => $"deleted-{userId:N}@deleted.zuno.invalid";

    private static readonly BookingStatus[] Open =
        [BookingStatus.Pending, BookingStatus.Confirmed, BookingStatus.Assigned, BookingStatus.InProgress];

    public async Task Handle(DeleteMyAccountCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new UnauthorizedAccessException("User is not authenticated.");

        var user = await dbContext.Users
            .Include(u => u.Role)
            .Include(u => u.BusinessOwnerProfile)
            .Include(u => u.CustomerProfile)
            .Include(u => u.WorkerProfile).ThenInclude(w => w!.PayoutDetail)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new EntityNotFoundException("User", userId);

        // A wrong password is the person's mistake to correct, not a lost session: a 400, not a 401.
        if (!passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new DomainException(DeleteAccountMessages.WrongPassword);
        }

        if (user.Role.Name == nameof(UserRoleType.SuperAdmin))
        {
            throw new DomainException(DeleteAccountMessages.Admin);
        }

        await EnsureNothingOpenAsync(user, cancellationToken);

        var now = clock.UtcNow;
        Anonymise(user, now);
        await RevokeSessionsAsync(user.Id, now, cancellationToken);
        await RemovePersonalRowsAsync(user, cancellationToken);

        if (user.BusinessOwnerProfile is { } business)
        {
            await CloseBusinessAsync(business, now, cancellationToken);
        }

        if (user.WorkerProfile is { } worker)
        {
            await CloseWorkerAsync(worker, now, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (user.BusinessOwnerProfile is not null)
        {
            await TakeAreaListingsOfflineAsync(user.Id, cancellationToken);
        }
    }

    private async Task EnsureNothingOpenAsync(User user, CancellationToken cancellationToken)
    {
        if (user.BusinessOwnerProfile is { } business)
        {
            var openBookings = await dbContext.Bookings
                .CountAsync(b => b.BusinessOwnerProfileId == business.Id && Open.Contains(b.BookingStatus), cancellationToken);
            if (openBookings > 0)
            {
                throw new DomainException(DeleteAccountMessages.OpenBookingsAsBusiness(openBookings));
            }

            var wages = await dbContext.BookingWorkerAssignments.CountAsync(
                    a => a.Booking.BusinessOwnerProfileId == business.Id
                        && a.AssignmentStatus == BookingWorkerAssignmentStatus.Completed
                        && a.PaymentStatus != PaymentStatus.Paid,
                    cancellationToken)
                + await dbContext.HiringPostApplications.CountAsync(
                    h => h.HiringPost.BusinessOwnerProfileId == business.Id
                        && h.ApplicationStatus == HiringPostApplicationStatus.Accepted
                        && h.PaymentStatus != PaymentStatus.Paid
                        && h.HiringPost.Booking != null
                        && h.HiringPost.Booking.BookingStatus == BookingStatus.Completed,
                    cancellationToken);
            if (wages > 0)
            {
                throw new DomainException(DeleteAccountMessages.WagesOwed(wages));
            }
        }

        if (user.CustomerProfile is { } customer)
        {
            var openBookings = await dbContext.Bookings
                .CountAsync(b => b.CustomerProfileId == customer.Id && Open.Contains(b.BookingStatus), cancellationToken);
            if (openBookings > 0)
            {
                throw new DomainException(DeleteAccountMessages.OpenBookingsAsCustomer(openBookings));
            }
        }

        if (user.WorkerProfile is { } worker)
        {
            var upcoming = await dbContext.BookingWorkerAssignments.CountAsync(
                    a => a.WorkerProfileId == worker.Id
                        && (a.AssignmentStatus == BookingWorkerAssignmentStatus.Assigned
                            || a.AssignmentStatus == BookingWorkerAssignmentStatus.Accepted)
                        && Open.Contains(a.Booking.BookingStatus),
                    cancellationToken)
                + await dbContext.HiringPostApplications.CountAsync(
                    h => h.WorkerProfileId == worker.Id
                        && h.ApplicationStatus == HiringPostApplicationStatus.Accepted
                        && h.HiringPost.Booking != null
                        && Open.Contains(h.HiringPost.Booking.BookingStatus),
                    cancellationToken);
            if (upcoming > 0)
            {
                throw new DomainException(DeleteAccountMessages.UpcomingJobs(upcoming));
            }

            var wagesDue = await dbContext.BookingWorkerAssignments.CountAsync(
                    a => a.WorkerProfileId == worker.Id
                        && a.AssignmentStatus == BookingWorkerAssignmentStatus.Completed
                        && a.PaymentStatus != PaymentStatus.Paid,
                    cancellationToken)
                + await dbContext.HiringPostApplications.CountAsync(
                    h => h.WorkerProfileId == worker.Id
                        && h.ApplicationStatus == HiringPostApplicationStatus.Accepted
                        && h.PaymentStatus != PaymentStatus.Paid
                        && h.HiringPost.Booking != null
                        && h.HiringPost.Booking.BookingStatus == BookingStatus.Completed,
                    cancellationToken);
            if (wagesDue > 0)
            {
                throw new DomainException(DeleteAccountMessages.WagesDue(wagesDue));
            }
        }
    }

    private void Anonymise(User user, DateTimeOffset now)
    {
        user.FirstName = DeletedFirstName;
        user.LastName = DeletedLastName;

        // The real email and mobile go, so the same person can sign up again with them. The database
        // needs one of the two on every account, so the email becomes a placeholder unique to this
        // row on the reserved ".invalid" domain, which no mail can ever reach.
        user.Email = TombstoneEmail(user.Id);
        user.PhoneNumber = null;
        user.EmailConfirmed = false;
        user.PhoneNumberConfirmed = false;
        user.ProfileImageUrl = null;

        // A password nobody knows, on top of the account being inactive: belt and braces.
        user.PasswordHash = passwordHasher.Hash(Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
        user.IsActive = false;
        user.Status = EntityStatus.Inactive;
        user.LockoutEndDate = null;
        user.FailedLoginAttempts = 0;
        user.ModifiedDate = now;

        if (user.CustomerProfile is { } customer)
        {
            customer.DefaultAddressId = null;
            customer.LocationDistrictId = null;
            customer.LocationSource = null;
            customer.LocationUpdatedAt = null;
        }
    }

    private async Task RevokeSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sessions = await dbContext.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in sessions)
        {
            token.RevokedAt = now;
            token.ReasonRevoked = "AccountDeleted";
        }
    }

    private async Task RemovePersonalRowsAsync(User user, CancellationToken cancellationToken)
    {
        // Addresses a booking points at are part of that booking's record and stay; the rest go.
        var kept = await dbContext.Bookings
            .Where(b => b.Address.OwnerUserId == user.Id)
            .Select(b => b.AddressId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var addresses = await dbContext.Addresses
            .Where(a => a.OwnerUserId == user.Id && !kept.Contains(a.Id))
            .ToListAsync(cancellationToken);
        if (user.BusinessOwnerProfile is { } business && business.BusinessAddressId is { } own && !kept.Contains(own))
        {
            business.BusinessAddressId = null;
        }

        foreach (var address in addresses)
        {
            dbContext.Addresses.Remove(address);
        }

        foreach (var notification in await dbContext.Notifications.Where(n => n.UserId == user.Id).ToListAsync(cancellationToken))
        {
            dbContext.Notifications.Remove(notification);
        }

        var owner = PhoneVerificationFields.AccountOwner(user.Id);
        foreach (var code in await dbContext.PhoneVerifications.Where(v => v.OwnerKey == owner).ToListAsync(cancellationToken))
        {
            dbContext.PhoneVerifications.Remove(code);
        }
    }

    private async Task CloseBusinessAsync(BusinessOwnerProfile business, DateTimeOffset now, CancellationToken cancellationToken)
    {
        business.BusinessName = DeletedBusinessName;
        business.BusinessType = null;
        business.GstNumber = null;
        business.Description = null;
        business.LogoUrl = null;
        business.UpiId = null;

        foreach (var service in await dbContext.BusinessServices
                     .Where(s => s.BusinessOwnerProfileId == business.Id && s.IsActive)
                     .ToListAsync(cancellationToken))
        {
            service.IsActive = false;
        }

        foreach (var vacancy in await dbContext.Vacancies
                     .Where(v => v.BusinessOwnerProfileId == business.Id
                         && (v.VacancyStatus == VacancyStatus.Open || v.VacancyStatus == VacancyStatus.AwaitingPayment))
                     .ToListAsync(cancellationToken))
        {
            vacancy.VacancyStatus = VacancyStatus.Stopped;
            vacancy.HiringStoppedAt = now;
        }

        foreach (var link in await dbContext.BusinessWorkers
                     .Where(w => w.BusinessOwnerProfileId == business.Id
                         && (w.AssignmentStatus == BusinessWorkerStatus.Invited || w.AssignmentStatus == BusinessWorkerStatus.Active))
                     .ToListAsync(cancellationToken))
        {
            link.AssignmentStatus = BusinessWorkerStatus.Removed;
        }
    }

    private async Task CloseWorkerAsync(WorkerProfile worker, DateTimeOffset now, CancellationToken cancellationToken)
    {
        worker.PhotoUrl = null;
        worker.CurrentLatitude = null;
        worker.CurrentLongitude = null;
        worker.AvailabilityStatus = AvailabilityStatus.Offline;

        // The row stays (past payouts point at it); the bank and UPI details on it go.
        if (worker.PayoutDetail is { } payout)
        {
            payout.UpiVpa = null;
            payout.AccountNumber = null;
            payout.IfscCode = null;
            payout.AccountHolderName = null;
            payout.ProviderFundAccountId = null;
        }

        foreach (var link in await dbContext.BusinessWorkers
                     .Where(w => w.WorkerProfileId == worker.Id
                         && (w.AssignmentStatus == BusinessWorkerStatus.Invited || w.AssignmentStatus == BusinessWorkerStatus.Active))
                     .ToListAsync(cancellationToken))
        {
            link.AssignmentStatus = BusinessWorkerStatus.Removed;
        }

        // Applications nobody has acted on yet would otherwise let a business hire someone gone.
        foreach (var application in await dbContext.HiringPostApplications
                     .Where(h => h.WorkerProfileId == worker.Id
                         && (h.ApplicationStatus == HiringPostApplicationStatus.Applied
                             || h.ApplicationStatus == HiringPostApplicationStatus.Confirmed))
                     .ToListAsync(cancellationToken))
        {
            application.ApplicationStatus = HiringPostApplicationStatus.Declined;
            application.WorkerRespondedAt = now;
        }
    }

    /// <summary>
    /// The business's live rent items and Marketplace posts, taken offline in those APIs. The account
    /// is deleted either way: a failure here is logged for an admin, never undoes the deletion.
    /// </summary>
    private async Task TakeAreaListingsOfflineAsync(Guid ownerUserId, CancellationToken cancellationToken)
    {
        foreach (var area in new[] { ListingArea.Rent, ListingArea.Marketplace })
        {
            try
            {
                var live = await areaListings.LiveAsync(area, ownerUserId, cancellationToken);
                if (live.Count > 0)
                {
                    await areaListings.PauseAsync(area, ownerUserId, [.. live.Select(l => l.Id)], cancellationToken);
                }
            }
            catch (AreaUnavailableException exception)
            {
                logger.LogError(
                    exception,
                    "[DeleteAccount] {Area} listings of deleted owner {OwnerUserId} could not be taken offline; take them offline by hand.",
                    area,
                    ownerUserId);
            }
        }
    }
}

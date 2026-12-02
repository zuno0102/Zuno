using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Authentication.Commands.DeleteMyAccount;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;
using BookingEntity = Zuno.Domain.Entities.Booking;

namespace Zuno.Application.UnitTests.Modules.Authentication.Commands.DeleteMyAccount;

/// <summary>
/// Deleting an account: refused, with what to finish, while it would leave someone stuck; otherwise
/// everything that identifies the person goes and the records the law needs stay, nameless.
/// </summary>
public class DeleteMyAccountCommandHandlerTests
{
    private const string Password = "Demo@12345";

    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IApplicationDbContext> _db = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<IAreaListings> _areas = new();
    private readonly DateTimeOffset _now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private readonly List<User> _users = [];
    private readonly List<BookingEntity> _bookings = [];
    private readonly List<BookingWorkerAssignment> _assignments = [];
    private readonly List<HiringPostApplication> _applications = [];
    private readonly List<RefreshToken> _tokens = [];
    private readonly List<Address> _addresses = [];
    private readonly List<Notification> _notifications = [];
    private readonly List<PhoneVerification> _codes = [];
    private readonly List<BusinessService> _services = [];
    private readonly List<Vacancy> _vacancies = [];
    private readonly List<BusinessWorker> _links = [];

    public DeleteMyAccountCommandHandlerTests()
    {
        _db.Setup(d => d.Users).Returns(() => TestDbSet.Over(_users));
        _db.Setup(d => d.Bookings).Returns(() => TestDbSet.Over(_bookings));
        _db.Setup(d => d.BookingWorkerAssignments).Returns(() => TestDbSet.Over(_assignments));
        _db.Setup(d => d.HiringPostApplications).Returns(() => TestDbSet.Over(_applications));
        _db.Setup(d => d.RefreshTokens).Returns(() => TestDbSet.Over(_tokens));
        _db.Setup(d => d.Addresses).Returns(() => TestDbSet.Over(_addresses));
        _db.Setup(d => d.Notifications).Returns(() => TestDbSet.Over(_notifications));
        _db.Setup(d => d.PhoneVerifications).Returns(() => TestDbSet.Over(_codes));
        _db.Setup(d => d.BusinessServices).Returns(() => TestDbSet.Over(_services));
        _db.Setup(d => d.Vacancies).Returns(() => TestDbSet.Over(_vacancies));
        _db.Setup(d => d.BusinessWorkers).Returns(() => TestDbSet.Over(_links));
        _hasher.Setup(h => h.Verify(Password, "hash")).Returns(true);
        _hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns((string p) => "scrambled:" + p);
        _clock.Setup(c => c.UtcNow).Returns(_now);
        _areas.Setup(a => a.LiveAsync(It.IsAny<ListingArea>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }

    private User Account(string role)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "priya@example.com",
            PhoneNumber = "9847043210",
            PhoneNumberConfirmed = true,
            FirstName = "Priya",
            LastName = "Nair",
            ProfileImageUrl = "/uploads/p.jpg",
            PasswordHash = "hash",
            Role = new Role { Name = role },
        };
        switch (role)
        {
            case nameof(UserRoleType.Customer):
                user.CustomerProfile = new CustomerProfile { Id = Guid.NewGuid(), UserId = user.Id, LocationDistrictId = Guid.NewGuid() };
                break;
            case nameof(UserRoleType.BusinessOwner):
                user.BusinessOwnerProfile = new BusinessOwnerProfile
                {
                    Id = Guid.NewGuid(), UserId = user.Id, BusinessName = "Priya Home Services", GstNumber = "32ABCDE1234F1Z5",
                    UpiId = "priya@upi", LogoUrl = "/uploads/logo.png", Description = "Cleaning",
                };
                break;
            case nameof(UserRoleType.Worker):
                user.WorkerProfile = new WorkerProfile
                {
                    Id = Guid.NewGuid(), UserId = user.Id, PhotoUrl = "/uploads/w.jpg", CurrentLatitude = 9.9m, CurrentLongitude = 76.3m,
                };
                user.WorkerProfile.PayoutDetail = new WorkerPayoutDetail
                {
                    WorkerProfileId = user.WorkerProfile.Id, UpiVpa = "ravi@upi", AccountNumber = "123", IfscCode = "SBIN0001", AccountHolderName = "Ravi",
                };
                break;
        }

        _users.Add(user);
        _currentUser.Setup(c => c.UserId).Returns(user.Id);
        return user;
    }

    private Task Delete(string password = Password, bool confirm = true) =>
        new DeleteMyAccountCommandHandler(
                _currentUser.Object, _db.Object, _hasher.Object, _clock.Object, _areas.Object,
                NullLogger<DeleteMyAccountCommandHandler>.Instance)
            .Handle(new DeleteMyAccountCommand { Password = password, Confirm = confirm }, CancellationToken.None);

    private static async Task<string> Refused(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which.Message;

    private BookingEntity BookingFor(User customerOrBusiness, BookingStatus status, Guid? businessId = null, Guid? customerId = null)
    {
        var booking = new BookingEntity
        {
            Id = Guid.NewGuid(),
            BusinessOwnerProfileId = businessId ?? Guid.NewGuid(),
            CustomerProfileId = customerId ?? Guid.NewGuid(),
            BookingStatus = status,
            Address = new Address { Id = Guid.NewGuid(), OwnerUserId = Guid.NewGuid() },
        };
        booking.AddressId = booking.Address.Id;
        _bookings.Add(booking);
        return booking;
    }

    // ---- Refusals -------------------------------------------------------------------------------

    [Fact]
    public async Task WrongPassword_IsRefusedAndNothingChanges()
    {
        var user = Account(nameof(UserRoleType.Customer));

        (await Refused(() => Delete("wrong"))).Should().Be(DeleteAccountMessages.WrongPassword);
        user.IsActive.Should().BeTrue();
        user.Email.Should().Be("priya@example.com");
    }

    [Fact]
    public async Task SuperAdmin_CantDeleteFromTheApp()
    {
        Account(nameof(UserRoleType.SuperAdmin));

        (await Refused(() => Delete())).Should().Be(DeleteAccountMessages.Admin);
    }

    [Theory]
    [InlineData(BookingStatus.Pending)]
    [InlineData(BookingStatus.Confirmed)]
    [InlineData(BookingStatus.Assigned)]
    [InlineData(BookingStatus.InProgress)]
    public async Task Business_WithAnOpenBooking_IsToldToFinishIt(BookingStatus status)
    {
        var user = Account(nameof(UserRoleType.BusinessOwner));
        BookingFor(user, status, businessId: user.BusinessOwnerProfile!.Id);

        (await Refused(() => Delete())).Should().Be(DeleteAccountMessages.OpenBookingsAsBusiness(1));
        user.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Business_WithWagesStillToPay_IsToldToSettleThem()
    {
        var user = Account(nameof(UserRoleType.BusinessOwner));
        var done = BookingFor(user, BookingStatus.Completed, businessId: user.BusinessOwnerProfile!.Id);
        _assignments.Add(new BookingWorkerAssignment
        {
            Booking = done, BookingId = done.Id, AssignmentStatus = BookingWorkerAssignmentStatus.Completed, PaymentStatus = PaymentStatus.Unpaid,
        });
        _assignments.Add(new BookingWorkerAssignment
        {
            Booking = done, BookingId = done.Id, AssignmentStatus = BookingWorkerAssignmentStatus.Completed, PaymentStatus = PaymentStatus.Disputed,
        });

        (await Refused(() => Delete())).Should().Be(DeleteAccountMessages.WagesOwed(2));
    }

    [Fact]
    public async Task Business_WhoseWagesAreAllPaid_CanDelete()
    {
        var user = Account(nameof(UserRoleType.BusinessOwner));
        var done = BookingFor(user, BookingStatus.Completed, businessId: user.BusinessOwnerProfile!.Id);
        _assignments.Add(new BookingWorkerAssignment
        {
            Booking = done, BookingId = done.Id, AssignmentStatus = BookingWorkerAssignmentStatus.Completed, PaymentStatus = PaymentStatus.Paid,
        });

        await Delete();

        user.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Customer_WithABookingInProgress_IsToldToFinishIt()
    {
        var user = Account(nameof(UserRoleType.Customer));
        BookingFor(user, BookingStatus.Confirmed, customerId: user.CustomerProfile!.Id);
        BookingFor(user, BookingStatus.Completed, customerId: user.CustomerProfile!.Id);

        (await Refused(() => Delete())).Should().Be(DeleteAccountMessages.OpenBookingsAsCustomer(1));
    }

    [Fact]
    public async Task Worker_OnAnUpcomingJob_IsToldToFinishIt()
    {
        var user = Account(nameof(UserRoleType.Worker));
        var job = BookingFor(user, BookingStatus.Assigned);
        _assignments.Add(new BookingWorkerAssignment
        {
            Booking = job, BookingId = job.Id, WorkerProfileId = user.WorkerProfile!.Id, AssignmentStatus = BookingWorkerAssignmentStatus.Accepted,
        });

        (await Refused(() => Delete())).Should().Be(DeleteAccountMessages.UpcomingJobs(1));
    }

    [Fact]
    public async Task Worker_WithWagesNotSettled_IsToldToWait()
    {
        var user = Account(nameof(UserRoleType.Worker));
        var job = BookingFor(user, BookingStatus.Completed);
        _assignments.Add(new BookingWorkerAssignment
        {
            Booking = job, BookingId = job.Id, WorkerProfileId = user.WorkerProfile!.Id,
            AssignmentStatus = BookingWorkerAssignmentStatus.Completed, PaymentStatus = PaymentStatus.AwaitingWorkerConfirmation,
        });

        (await Refused(() => Delete())).Should().Be(DeleteAccountMessages.WagesDue(1));
    }

    [Fact]
    public void TheValidator_NeedsThePasswordAndTheConfirmation()
    {
        var errors = new DeleteMyAccountCommandValidator()
            .Validate(new DeleteMyAccountCommand { Password = "", Confirm = false }).Errors
            .Select(e => e.ErrorMessage);

        errors.Should().BeEquivalentTo(
            "Enter your password to delete your account.", "Confirm that you want to delete your account.");
    }

    // ---- What deleting does ---------------------------------------------------------------------

    [Fact]
    public async Task Deleting_RemovesEverythingThatIdentifiesThePerson()
    {
        var user = Account(nameof(UserRoleType.Customer));

        await Delete();

        user.FirstName.Should().Be(DeleteMyAccountCommandHandler.DeletedFirstName);
        user.LastName.Should().Be(DeleteMyAccountCommandHandler.DeletedLastName);
        user.Email.Should().Be(DeleteMyAccountCommandHandler.TombstoneEmail(user.Id), "the real email is freed for a new sign-up");
        user.Email.Should().EndWith(".invalid", "no mail can reach the placeholder");
        user.PhoneNumber.Should().BeNull("the same mobile can sign up again");
        user.PhoneNumberConfirmed.Should().BeFalse();
        user.ProfileImageUrl.Should().BeNull();
        user.PasswordHash.Should().NotBe("hash", "the old password no longer opens it");
        user.IsActive.Should().BeFalse("an inactive account can't sign in");
        user.IsDeleted.Should().BeFalse("the row stays: bookings and payments point at it");
        user.CustomerProfile!.LocationDistrictId.Should().BeNull();
        _db.Verify(d => d.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Deleting_EndsEverySession()
    {
        var user = Account(nameof(UserRoleType.Customer));
        _tokens.Add(new RefreshToken { UserId = user.Id, TokenHash = "a" });
        _tokens.Add(new RefreshToken { UserId = user.Id, TokenHash = "b" });
        var someoneElses = new RefreshToken { UserId = Guid.NewGuid(), TokenHash = "c" };
        _tokens.Add(someoneElses);

        await Delete();

        _tokens.Where(t => t.UserId == user.Id).Should().OnlyContain(t => t.RevokedAt == _now && t.ReasonRevoked == "AccountDeleted");
        someoneElses.RevokedAt.Should().BeNull();
    }

    [Fact]
    public async Task Deleting_KeepsAddressesABookingNeeds_AndRemovesTheRest()
    {
        var user = Account(nameof(UserRoleType.Customer));
        var booked = new Address { Id = Guid.NewGuid(), OwnerUserId = user.Id, Line1 = "14 Lake View Rd" };
        var spare = new Address { Id = Guid.NewGuid(), OwnerUserId = user.Id, Line1 = "2 Hill St" };
        _addresses.AddRange([booked, spare]);
        _bookings.Add(new BookingEntity { Id = Guid.NewGuid(), CustomerProfileId = user.CustomerProfile!.Id, BookingStatus = BookingStatus.Completed, Address = booked, AddressId = booked.Id });
        _notifications.Add(new Notification { UserId = user.Id });

        await Delete();

        _addresses.Should().ContainSingle().Which.Should().BeSameAs(booked);
        _notifications.Should().BeEmpty();
        _bookings.Should().ContainSingle("the booking is a record that stays");
    }

    [Fact]
    public async Task Deleting_ABusiness_TakesEverythingOffline()
    {
        var user = Account(nameof(UserRoleType.BusinessOwner));
        var business = user.BusinessOwnerProfile!;
        var service = new BusinessService { BusinessOwnerProfileId = business.Id, IsActive = true };
        var vacancy = new Vacancy { BusinessOwnerProfileId = business.Id, VacancyStatus = VacancyStatus.Open };
        var crew = new BusinessWorker { BusinessOwnerProfileId = business.Id, AssignmentStatus = BusinessWorkerStatus.Active };
        _services.Add(service);
        _vacancies.Add(vacancy);
        _links.Add(crew);
        var rentItem = Guid.NewGuid();
        _areas.Setup(a => a.LiveAsync(ListingArea.Rent, user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AreaListing(rentItem, _now)]);

        await Delete();

        business.BusinessName.Should().Be(DeleteMyAccountCommandHandler.DeletedBusinessName);
        business.GstNumber.Should().BeNull();
        business.UpiId.Should().BeNull();
        business.LogoUrl.Should().BeNull();
        service.IsActive.Should().BeFalse();
        vacancy.VacancyStatus.Should().Be(VacancyStatus.Stopped);
        crew.AssignmentStatus.Should().Be(BusinessWorkerStatus.Removed);
        _areas.Verify(a => a.PauseAsync(
            ListingArea.Rent, user.Id, It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == rentItem), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Deleting_ABusiness_StillHappensWhenRentOrMarketplaceIsUnreachable()
    {
        var user = Account(nameof(UserRoleType.BusinessOwner));
        _areas.Setup(a => a.LiveAsync(It.IsAny<ListingArea>(), user.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AreaUnavailableException(ListingArea.Rent));

        await Delete();

        user.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Deleting_AWorker_RemovesPayoutDetailsAndPendingApplications()
    {
        var user = Account(nameof(UserRoleType.Worker));
        var worker = user.WorkerProfile!;
        var pending = new HiringPostApplication { WorkerProfileId = worker.Id, ApplicationStatus = HiringPostApplicationStatus.Applied };
        _applications.Add(pending);

        await Delete();

        worker.PhotoUrl.Should().BeNull();
        worker.CurrentLatitude.Should().BeNull();
        worker.AvailabilityStatus.Should().Be(AvailabilityStatus.Offline);
        worker.PayoutDetail!.UpiVpa.Should().BeNull();
        worker.PayoutDetail.AccountNumber.Should().BeNull();
        worker.PayoutDetail.IfscCode.Should().BeNull();
        pending.ApplicationStatus.Should().Be(HiringPostApplicationStatus.Declined);
    }
}

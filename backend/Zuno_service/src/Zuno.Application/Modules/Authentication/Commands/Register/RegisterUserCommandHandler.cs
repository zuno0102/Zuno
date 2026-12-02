using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Business.Common;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.Authentication.Common;
using Zuno.Application.Modules.Authentication.DTOs;
using Zuno.Application.Modules.Authentication.Events;
using Zuno.Application.Modules.Authentication.PhoneCheck;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.Authentication.Commands.Register;

public class RegisterUserCommandHandler(
    IApplicationDbContext dbContext,
    IUserRepository userRepository,
    IRefreshTokenRepository refreshTokenRepository,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    IDateTimeProvider dateTimeProvider,
    IOptions<JwtSettings> jwtSettings,
    BusinessApproval businessApproval,
    RefreshTokenFactory refreshTokenFactory,
    PhoneCodes phoneCodes,
    IPublisher publisher) : IRequestHandler<RegisterUserCommand, AuthResponseDto>
{
    public async Task<AuthResponseDto> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        var role = await dbContext.Roles
            .FirstOrDefaultAsync(r => r.Name == request.Role, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(Role), request.Role);

        // While the mobile check is on, no account is made until the code sent to its number is
        // right. The used code is saved together with the account below, so a failure there leaves
        // the code unused.
        var phoneConfirmed = false;
        if (phoneCodes.IsOn)
        {
            await phoneCodes.CheckAsync(
                PhoneVerificationFields.SignUpOwner,
                request.PhoneNumber!,
                request.PhoneCode,
                request.FirebaseIdToken,
                cancellationToken);
            phoneConfirmed = true;
        }

        var user = new User
        {
            Email = request.Email,
            PhoneNumber = request.PhoneNumber,
            PhoneNumberConfirmed = phoneConfirmed,
            PasswordHash = passwordHasher.Hash(request.Password),
            FirstName = request.FirstName,
            LastName = request.LastName,
            RoleId = role.Id,
        };
        user.Role = role;

        CreateRoleProfile(user, request.Role);

        // Approved straight away only when auto-approval is on and the business passes the check;
        // otherwise it waits for an admin.
        if (user.BusinessOwnerProfile is { } business)
        {
            await businessApproval.TryAutoApproveAsync(business, cancellationToken);
        }

        userRepository.Add(user);

        var (refreshToken, rawRefreshToken) = refreshTokenFactory.Create(user.Id, request.IpAddress);
        refreshTokenRepository.Add(refreshToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        await publisher.Publish(new UserRegisteredEvent(user.Id, user.Email, user.FirstName), cancellationToken);

        return BuildAuthResponse(user, rawRefreshToken);
    }

    private void CreateRoleProfile(User user, string roleName)
    {
        if (roleName == nameof(Domain.Enums.UserRoleType.Customer))
        {
            user.CustomerProfile = new CustomerProfile { UserId = user.Id };
        }
        else if (roleName == nameof(Domain.Enums.UserRoleType.BusinessOwner))
        {
            user.BusinessOwnerProfile = new BusinessOwnerProfile { UserId = user.Id, BusinessName = $"{user.FirstName} {user.LastName}" };
        }
        else if (roleName == nameof(Domain.Enums.UserRoleType.Worker))
        {
            user.WorkerProfile = new WorkerProfile { UserId = user.Id };
        }
    }

    private AuthResponseDto BuildAuthResponse(User user, string rawRefreshToken) => new()
    {
        AccessToken = jwtTokenService.GenerateAccessToken(user),
        RefreshToken = rawRefreshToken,
        AccessTokenExpiresAt = dateTimeProvider.UtcNow.AddMinutes(jwtSettings.Value.AccessTokenExpiryMinutes),
        User = user.ToDto(),
    };
}

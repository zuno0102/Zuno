using MediatR;
using Microsoft.EntityFrameworkCore;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.Moderation;

public record BlockedUserDto(Guid UserId, string Name, DateTimeOffset BlockedAt);

public record BlockCheckDto(bool Blocked);

public class BlockUserCommand(Guid userId) : IRequest<BlockedUserDto>
{
    public Guid UserId { get; } = userId;
}

public class UnblockUserCommand(Guid userId) : IRequest
{
    public Guid UserId { get; } = userId;
}

public class GetMyBlocksQuery : IRequest<IReadOnlyList<BlockedUserDto>>;

/// <summary>For the Rent and Marketplace APIs: whether either of two people blocked the other.</summary>
public record IsBlockedEitherWayQuery(Guid FirstUserId, Guid SecondUserId) : IRequest<BlockCheckDto>;

public static class BlockMessages
{
    public const string Self = "You can't block yourself.";

    public const string Unknown = "That person isn't on Zuno.";

    /// <summary>The sender blocked the other person.</summary>
    public const string YouBlocked = "You blocked this person. Unblock them in Profile, Blocked users, to send a message.";

    /// <summary>The other person blocked the sender. Says no more than it must.</summary>
    public const string Blocked = "You can't send messages to this person.";
}

/// <summary>The one rule every conversation checks before a message is saved.</summary>
public static class MessageBlocks
{
    /// <summary>Throws when either person blocked the other.</summary>
    public static async Task EnsureCanMessageAsync(
        IApplicationDbContext dbContext, Guid senderUserId, Guid recipientUserId, CancellationToken cancellationToken)
    {
        if (recipientUserId == Guid.Empty || senderUserId == recipientUserId)
        {
            return;
        }

        var blocks = await dbContext.UserBlocks
            .Where(b => (b.BlockerUserId == senderUserId && b.BlockedUserId == recipientUserId)
                || (b.BlockerUserId == recipientUserId && b.BlockedUserId == senderUserId))
            .Select(b => b.BlockerUserId)
            .ToListAsync(cancellationToken);

        if (blocks.Contains(senderUserId))
        {
            throw new DomainException(BlockMessages.YouBlocked);
        }

        if (blocks.Contains(recipientUserId))
        {
            throw new DomainException(BlockMessages.Blocked);
        }
    }
}

public class UserBlockHandlers(
    ICurrentUserService currentUser,
    IApplicationDbContext dbContext,
    IDateTimeProvider clock) :
    IRequestHandler<BlockUserCommand, BlockedUserDto>,
    IRequestHandler<UnblockUserCommand>,
    IRequestHandler<GetMyBlocksQuery, IReadOnlyList<BlockedUserDto>>,
    IRequestHandler<IsBlockedEitherWayQuery, BlockCheckDto>
{
    public async Task<BlockedUserDto> Handle(BlockUserCommand request, CancellationToken cancellationToken)
    {
        var me = Me();
        if (request.UserId == me)
        {
            throw new DomainException(BlockMessages.Self);
        }

        var person = await dbContext.Users
            .Where(u => u.Id == request.UserId)
            .Select(u => new { u.FirstName, u.LastName })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(BlockMessages.Unknown);
        var name = $"{person.FirstName} {person.LastName}".Trim();

        var existing = await dbContext.UserBlocks
            .FirstOrDefaultAsync(b => b.BlockerUserId == me && b.BlockedUserId == request.UserId, cancellationToken);
        if (existing is not null)
        {
            return new BlockedUserDto(request.UserId, name, existing.CreatedAt);
        }

        var block = new UserBlock { BlockerUserId = me, BlockedUserId = request.UserId, CreatedAt = clock.UtcNow };
        dbContext.UserBlocks.Add(block);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Blocked twice at once: the first one stands, which is the same outcome.
        }

        return new BlockedUserDto(request.UserId, name, block.CreatedAt);
    }

    public async Task Handle(UnblockUserCommand request, CancellationToken cancellationToken)
    {
        var me = Me();
        var block = await dbContext.UserBlocks
            .FirstOrDefaultAsync(b => b.BlockerUserId == me && b.BlockedUserId == request.UserId, cancellationToken);
        if (block is null)
        {
            return;
        }

        dbContext.UserBlocks.Remove(block);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BlockedUserDto>> Handle(GetMyBlocksQuery request, CancellationToken cancellationToken)
    {
        var me = Me();
        var rows = await (
                from b in dbContext.UserBlocks
                where b.BlockerUserId == me
                join u in dbContext.Users on b.BlockedUserId equals u.Id
                orderby b.CreatedAt descending
                select new { b.BlockedUserId, u.FirstName, u.LastName, b.CreatedAt })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new BlockedUserDto(r.BlockedUserId, $"{r.FirstName} {r.LastName}".Trim(), r.CreatedAt)).ToList();
    }

    public async Task<BlockCheckDto> Handle(IsBlockedEitherWayQuery request, CancellationToken cancellationToken)
    {
        var blocked = await dbContext.UserBlocks.AnyAsync(
            b => (b.BlockerUserId == request.FirstUserId && b.BlockedUserId == request.SecondUserId)
                || (b.BlockerUserId == request.SecondUserId && b.BlockedUserId == request.FirstUserId),
            cancellationToken);
        return new BlockCheckDto(blocked);
    }

    private Guid Me() => currentUser.UserId ?? throw new UnauthorizedAccessException("User is not authenticated.");
}

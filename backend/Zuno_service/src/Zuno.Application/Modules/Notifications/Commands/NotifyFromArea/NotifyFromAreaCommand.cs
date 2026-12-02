using FluentValidation;
using MediatR;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Enums;

namespace Zuno.Application.Modules.Notifications.Commands.NotifyFromArea;

/// <summary>
/// A notification raised by the Rent or Marketplace API (a rent booking, a Marketplace order), stored
/// here like any other so it reaches the same bell and phone shade.
/// </summary>
/// <remarks>
/// Kind and target come as names, the way the APIs and the app already speak about them. Only the
/// Rent and Marketplace kinds and targets are accepted: the other APIs can tell somebody about their
/// own orders, never pose as a Service booking.
/// </remarks>
public class NotifyFromAreaCommand : IRequest<Unit>
{
    public List<Guid> UserIds { get; set; } = [];

    public string Kind { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string Target { get; set; } = string.Empty;

    public Guid TargetId { get; set; }
}

public static class AreaNotifications
{
    public static readonly NotificationKind[] Kinds =
    [
        NotificationKind.RentalBooked,
        NotificationKind.RentalAdvancePaid,
        NotificationKind.RentalCancelledByCustomer,
        NotificationKind.RentalOrderUpdated,
        NotificationKind.RentalMessage,
        NotificationKind.MarketplaceOrderPlaced,
        NotificationKind.MarketplaceOrderUpdated,
        NotificationKind.MarketplaceOrderCancelled,
        NotificationKind.MarketplaceB2BRequested,
        NotificationKind.MarketplaceB2BAnswered,
    ];

    public static readonly NotificationTarget[] Targets =
    [
        NotificationTarget.RentalOrder,
        NotificationTarget.RentalOrderChat,
        NotificationTarget.MarketplaceOrder,
        NotificationTarget.MarketplaceB2B,
    ];

    // Names only: Enum.TryParse would also take "70", a number the other APIs never send.
    public static bool TryKind(string name, out NotificationKind kind)
    {
        kind = default;
        return !string.IsNullOrWhiteSpace(name) && !int.TryParse(name, out _)
            && Enum.TryParse(name, ignoreCase: false, out kind) && Kinds.Contains(kind);
    }

    public static bool TryTarget(string name, out NotificationTarget target)
    {
        target = default;
        return !string.IsNullOrWhiteSpace(name) && !int.TryParse(name, out _)
            && Enum.TryParse(name, ignoreCase: false, out target) && Targets.Contains(target);
    }
}

public class NotifyFromAreaCommandValidator : AbstractValidator<NotifyFromAreaCommand>
{
    public NotifyFromAreaCommandValidator()
    {
        RuleFor(x => x.UserIds).NotEmpty().Must(ids => ids.Count <= 50);
        RuleFor(x => x.Kind).Must(k => AreaNotifications.TryKind(k, out _)).WithMessage("Unknown notification kind.");
        RuleFor(x => x.Target).Must(t => AreaNotifications.TryTarget(t, out _)).WithMessage("Unknown notification target.");
        RuleFor(x => x.Title).NotEmpty();
        RuleFor(x => x.TargetId).NotEmpty();
    }
}

public class NotifyFromAreaCommandHandler(INotificationSender notifications) : IRequestHandler<NotifyFromAreaCommand, Unit>
{
    public async Task<Unit> Handle(NotifyFromAreaCommand request, CancellationToken cancellationToken)
    {
        AreaNotifications.TryKind(request.Kind, out var kind);
        AreaNotifications.TryTarget(request.Target, out var target);

        await notifications.NotifyManyAsync(
            request.UserIds, kind, request.Title.Trim(), request.Body.Trim(), target, request.TargetId, cancellationToken);
        return Unit.Value;
    }
}

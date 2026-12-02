using FluentAssertions;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Notifications.Commands.NotifyFromArea;
using Zuno.Domain.Enums;

namespace Zuno.Application.UnitTests.Modules.Notifications;

/// <summary>
/// Rent and Marketplace news arriving at the one bell: stored like any notification, and only for
/// the Rent and Marketplace kinds and targets — the other APIs can never pose as a Service booking.
/// </summary>
public class NotifyFromAreaCommandTests
{
    private static NotifyFromAreaCommand Command(string kind = "RentalBooked", string target = "RentalOrder") => new()
    {
        UserIds = [Guid.NewGuid()],
        Kind = kind,
        Title = "New rent booking",
        Body = "Priya booked 50 × Chair for 6–7 Dec.",
        Target = target,
        TargetId = Guid.NewGuid(),
    };

    [Fact]
    public async Task A_rent_notice_is_stored_for_its_people_with_its_kind_and_target()
    {
        var sender = new Mock<INotificationSender>();
        var command = Command();

        await new NotifyFromAreaCommandHandler(sender.Object).Handle(command, CancellationToken.None);

        sender.Verify(s => s.NotifyManyAsync(
            command.UserIds,
            NotificationKind.RentalBooked,
            "New rent booking",
            "Priya booked 50 × Chair for 6–7 Dec.",
            NotificationTarget.RentalOrder,
            command.TargetId,
            It.IsAny<CancellationToken>()));
    }

    [Theory]
    [InlineData("RentalBooked", "RentalOrder", true)]
    [InlineData("RentalMessage", "RentalOrderChat", true)]
    [InlineData("MarketplaceOrderPlaced", "MarketplaceOrder", true)]
    [InlineData("MarketplaceB2BRequested", "MarketplaceB2B", true)]
    [InlineData("BookingConfirmed", "RentalOrder", false)]
    [InlineData("RentalBooked", "Booking", false)]
    [InlineData("WagePaid", "Payouts", false)]
    [InlineData("NotAKind", "RentalOrder", false)]
    [InlineData("70", "RentalOrder", false)]
    public void Only_rent_and_marketplace_kinds_and_targets_are_accepted(string kind, string target, bool valid) =>
        new NotifyFromAreaCommandValidator().Validate(Command(kind, target)).IsValid.Should().Be(valid);

    [Fact]
    public void A_notice_needs_somebody_to_tell_and_something_to_open() =>
        new NotifyFromAreaCommandValidator().Validate(new NotifyFromAreaCommand
        {
            Kind = "RentalBooked", Target = "RentalOrder", Title = "New rent booking",
        }).Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(["UserIds", "TargetId"]);
}

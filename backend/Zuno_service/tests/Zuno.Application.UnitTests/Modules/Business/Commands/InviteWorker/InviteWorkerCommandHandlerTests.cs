using FluentAssertions;
using MediatR;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Business.Commands.InviteWorker;
using Zuno.Application.Modules.Business.Common;
using Zuno.Application.Modules.Business.Events;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.UnitTests.Modules.Business.Commands.InviteWorker;

/// <summary>
/// Inviting a worker by the email or mobile they signed up with: who can be invited, and the
/// message the business reads for each one who can't.
/// </summary>
public class InviteWorkerCommandHandlerTests
{
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<IBusinessOwnerProfileRepository> _businesses = new();
    private readonly Mock<IBusinessWorkerRepository> _businessWorkers = new();
    private readonly Mock<IApplicationDbContext> _db = new();
    private readonly Mock<IPublisher> _publisher = new();
    private readonly DateTimeOffset _now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    private readonly User _owner = new() { Id = Guid.NewGuid(), Email = "owner@shop.in", FirstName = "Asha" };
    private readonly BusinessOwnerProfile _business;
    private readonly User _workerUser = new()
    {
        Id = Guid.NewGuid(),
        Email = "Ravi.Kumar@Example.com",
        PhoneNumber = "9876543210",
        FirstName = "Ravi",
        LastName = "Kumar",
    };

    private readonly WorkerProfile _worker;
    private readonly User _customer = new() { Id = Guid.NewGuid(), Email = "meena@example.com", PhoneNumber = "9123456780" };

    private readonly InviteWorkerCommandHandler _sut;

    public InviteWorkerCommandHandlerTests()
    {
        _business = new BusinessOwnerProfile { Id = Guid.NewGuid(), UserId = _owner.Id, BusinessName = "Asha Home Services" };
        _worker = new WorkerProfile { Id = Guid.NewGuid(), UserId = _workerUser.Id, User = _workerUser };

        _currentUser.Setup(c => c.UserId).Returns(_owner.Id);
        _clock.Setup(c => c.UtcNow).Returns(_now);
        _businesses.Setup(r => r.GetByUserIdAsync(_owner.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_business);
        _db.Setup(d => d.Users).Returns(TestDbSet.From(_owner, _workerUser, _customer));
        _db.Setup(d => d.WorkerProfiles).Returns(TestDbSet.From(_worker));

        _sut = new InviteWorkerCommandHandler(
            _currentUser.Object, _clock.Object, _businesses.Object, _businessWorkers.Object, _db.Object, _publisher.Object);
    }

    private Task<Zuno.Application.Modules.Business.DTOs.BusinessWorkerDto> Invite(string identifier) =>
        _sut.Handle(new InviteWorkerCommand { WorkerIdentifier = identifier }, CancellationToken.None);

    private void AlreadyLinked(BusinessWorkerStatus status) =>
        _businessWorkers
            .Setup(r => r.GetByBusinessAndWorkerAsync(_business.Id, _worker.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BusinessWorker
            {
                BusinessOwnerProfileId = _business.Id,
                WorkerProfileId = _worker.Id,
                WorkerProfile = _worker,
                AssignmentStatus = status,
            });

    [Fact]
    public async Task UnknownEmail_SaysNoOneSignedUpWithIt()
    {
        var act = () => Invite("nobody@example.com");

        (await act.Should().ThrowAsync<DomainException>()).Which.Message.Should()
            .Be("No one has signed up on Zuno with nobody@example.com. Check it, or ask them to sign up as a worker and then invite them again.");
    }

    [Fact]
    public async Task UnknownMobile_SaysNoOneSignedUpWithIt()
    {
        var act = () => Invite("98000 00000");

        (await act.Should().ThrowAsync<DomainException>()).Which.Message.Should()
            .StartWith("No one has signed up on Zuno with 98000 00000.");
    }

    [Theory]
    [InlineData("ravi")]
    [InlineData("12345")]
    [InlineData("5876543210")]
    public async Task NeitherEmailNorMobile_AsksForOne(string typed)
    {
        var act = () => Invite(typed);

        (await act.Should().ThrowAsync<DomainException>()).Which.Message.Should()
            .Be($"\"{typed}\" is not an email or a mobile number. Enter the email or the 10-digit mobile number the worker signed up with.");
    }

    [Theory]
    [InlineData("owner@shop.in")]
    [InlineData("OWNER@shop.in")]
    public async Task OwnAccount_IsRefused(string typed)
    {
        var act = () => Invite(typed);

        (await act.Should().ThrowAsync<DomainException>()).Which.Message.Should().StartWith("That is your own account.");
    }

    [Theory]
    [InlineData("meena@example.com")]
    [InlineData("9123456780")]
    public async Task AccountThatIsNotAWorker_SaysSoWithoutNamingTheRole(string typed)
    {
        var act = () => Invite(typed);

        var message = (await act.Should().ThrowAsync<DomainException>()).Which.Message;
        message.Should().Be($"{typed} is signed up on Zuno, but not as a worker, so they can't be invited. Ask them to sign up as a worker.");
        message.Should().NotContain("Customer");
    }

    [Theory]
    [InlineData("ravi.kumar@example.com")]
    [InlineData("  RAVI.KUMAR@EXAMPLE.COM ")]
    [InlineData("9876543210")]
    [InlineData("+91 98765 43210")]
    [InlineData("098765-43210")]
    [InlineData("919876543210")]
    public async Task Worker_IsFound_HoweverTheEmailOrMobileIsTyped(string typed)
    {
        var result = await Invite(typed);

        result.Status.Should().Be(nameof(BusinessWorkerStatus.Invited));
        _businessWorkers.Verify(r => r.Add(It.Is<BusinessWorker>(w =>
            w.WorkerProfileId == _worker.Id && w.BusinessOwnerProfileId == _business.Id && w.InvitedAt == _now)), Times.Once);
        _db.Verify(d => d.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _publisher.Verify(p => p.Publish(
            It.Is<WorkerInvitedEvent>(e => e.WorkerUserId == _workerUser.Id),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AlreadyInvited_SaysTheyHaveNotAnsweredYet()
    {
        AlreadyLinked(BusinessWorkerStatus.Invited);

        var act = () => Invite("ravi.kumar@example.com");

        (await act.Should().ThrowAsync<DomainException>()).Which.Message.Should()
            .Be("You have already invited Ravi Kumar. They haven't answered yet.");
        _db.Verify(d => d.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AlreadyActive_SaysTheyAreInTheList()
    {
        AlreadyLinked(BusinessWorkerStatus.Active);

        var act = () => Invite("9876543210");

        (await act.Should().ThrowAsync<DomainException>()).Which.Message.Should()
            .Be("Ravi Kumar is already in your workers list.");
    }

    [Theory]
    [InlineData(BusinessWorkerStatus.Rejected)]
    [InlineData(BusinessWorkerStatus.Removed)]
    public async Task TurnedDownOrRemovedBefore_CanBeInvitedAgain(BusinessWorkerStatus before)
    {
        AlreadyLinked(before);

        var result = await Invite("ravi.kumar@example.com");

        result.Status.Should().Be(nameof(BusinessWorkerStatus.Invited));
        _businessWorkers.Verify(r => r.Add(It.IsAny<BusinessWorker>()), Times.Never);
        _db.Verify(d => d.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task NoMessage_EverNamesAnInternalEntity()
    {
        foreach (var typed in new[] { "nobody@example.com", "ravi", "owner@shop.in", "meena@example.com" })
        {
            var act = () => Invite(typed);
            (await act.Should().ThrowAsync<DomainException>()).Which.Message.Should()
                .NotContain("Entity").And.NotContain("WorkerProfile").And.NotContain("not found");
        }
    }

    [Theory]
    [InlineData("9876543210", "9876543210")]
    [InlineData("+919876543210", "9876543210")]
    [InlineData("+91 98765-43210", "9876543210")]
    [InlineData("09876543210", "9876543210")]
    [InlineData("919876543210", "9876543210")]
    [InlineData("1234567890", null)]
    [InlineData("98765", null)]
    [InlineData("ravi@example.com", null)]
    public void MobileDigits_ReadsAnIndianMobileHoweverTyped(string typed, string? expected) =>
        WorkerInviteLookup.MobileDigits(typed).Should().Be(expected);
}

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Moderation;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.UnitTests.Modules.Moderation;

/// <summary>
/// Reporting content, blocking people, and the Super Admin settling reports: what each refuses and
/// what each changes.
/// </summary>
public class ModerationTests
{
    private readonly DateTimeOffset _now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private readonly List<ContentReport> _reports = [];
    private readonly List<UserBlock> _blocks = [];
    private readonly List<User> _users = [];
    private readonly List<Rating> _ratings = [];
    private readonly List<BusinessService> _services = [];
    private readonly List<BookingMessage> _bookingMessages = [];
    private readonly List<WorkMessage> _workMessages = [];
    private readonly List<BusinessOwnerProfile> _businesses = [];
    private readonly Mock<IApplicationDbContext> _db = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<IAreaListings> _areas = new();
    private readonly Mock<IBusinessReputationService> _reputation = new();

    private readonly User _asha = new() { Id = Guid.NewGuid(), FirstName = "Asha", LastName = "Rao" };
    private readonly User _ravi = new() { Id = Guid.NewGuid(), FirstName = "Ravi", LastName = "Kumar" };
    private readonly User _admin = new() { Id = Guid.NewGuid(), FirstName = "Super", LastName = "Admin" };

    public ModerationTests()
    {
        _users.AddRange([_asha, _ravi, _admin]);
        _db.Setup(d => d.ContentReports).Returns(() => TestDbSet.Over(_reports));
        _db.Setup(d => d.UserBlocks).Returns(() => TestDbSet.Over(_blocks));
        _db.Setup(d => d.Users).Returns(() => TestDbSet.Over(_users));
        _db.Setup(d => d.Ratings).Returns(() => TestDbSet.Over(_ratings));
        _db.Setup(d => d.BusinessServices).Returns(() => TestDbSet.Over(_services));
        _db.Setup(d => d.BookingMessages).Returns(() => TestDbSet.Over(_bookingMessages));
        _db.Setup(d => d.WorkMessages).Returns(() => TestDbSet.Over(_workMessages));
        _db.Setup(d => d.BusinessOwnerProfiles).Returns(() => TestDbSet.Over(_businesses));
        _clock.Setup(c => c.UtcNow).Returns(() => _now);
        As(_asha);
    }

    private void As(User user) => _currentUser.Setup(c => c.UserId).Returns(user.Id);

    private ContentReportHandlers Reports() => new(_currentUser.Object, _db.Object, _clock.Object);

    private UserBlockHandlers Blocks() => new(_currentUser.Object, _db.Object, _clock.Object);

    private AdminReportHandlers Admin() => new(
        _currentUser.Object, _db.Object, _clock.Object, _areas.Object, _reputation.Object, NullLogger<AdminReportHandlers>.Instance);

    private static SubmitReportCommand Report(Guid contentId, string area = "Marketplace", string type = "Post", Guid? owner = null) => new()
    {
        Area = area,
        ContentType = type,
        ContentId = contentId,
        ReportedUserId = owner,
        Reason = "ScamOrFraud",
        Details = "  Asks for money upfront  ",
    };

    private static async Task<string> Says(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which.Message;

    // ---- Reporting ------------------------------------------------------------------------------

    [Fact]
    public async Task Report_IsSavedOpenAndThanksThePerson()
    {
        var post = Guid.NewGuid();

        var sent = await Reports().Handle(Report(post, owner: _ravi.Id), CancellationToken.None);

        sent.Message.Should().Be(ReportMessages.Thanks);
        var saved = _reports.Should().ContainSingle().Subject;
        saved.Area.Should().Be(ListingArea.Marketplace);
        saved.ContentType.Should().Be(ReportContentType.Post);
        saved.Reason.Should().Be(ReportReason.ScamOrFraud);
        saved.Details.Should().Be("Asks for money upfront");
        saved.Status.Should().Be(ReportStatus.Open);
        saved.ReporterUserId.Should().Be(_asha.Id);
    }

    [Fact]
    public async Task Report_TheSameThingTwice_SaysItIsAlreadyReported()
    {
        var post = Guid.NewGuid();
        await Reports().Handle(Report(post), CancellationToken.None);

        (await Says(() => Reports().Handle(Report(post), CancellationToken.None))).Should().Be(ReportMessages.AlreadyReported);
    }

    [Fact]
    public async Task Report_PastTheDailyLimit_IsRefused()
    {
        for (var i = 0; i < ContentReportHandlers.MaxPerDay; i++)
        {
            _reports.Add(new ContentReport { ReporterUserId = _asha.Id, ContentId = Guid.NewGuid(), CreatedAt = _now.AddHours(-2) });
        }

        (await Says(() => Reports().Handle(Report(Guid.NewGuid()), CancellationToken.None))).Should().Be(ReportMessages.TooMany);
    }

    [Fact]
    public async Task Report_OwnContent_IsRefused() =>
        (await Says(() => Reports().Handle(Report(Guid.NewGuid(), owner: _asha.Id), CancellationToken.None)))
            .Should().Be(ReportMessages.Self);

    [Theory]
    [InlineData("Moon", "Post", "Spam")]
    [InlineData("Marketplace", "Poem", "Spam")]
    [InlineData("Marketplace", "Post", "Boring")]
    public void Report_UnknownValues_AreRefusedByTheValidator(string area, string type, string reason) =>
        new SubmitReportCommandValidator().Validate(new SubmitReportCommand
        {
            Area = area, ContentType = type, ContentId = Guid.NewGuid(), Reason = reason,
        }).IsValid.Should().BeFalse();

    [Fact]
    public async Task Reasons_AreListedInOrderWithTheirWords()
    {
        var reasons = await Reports().Handle(new GetReportReasonsQuery(), CancellationToken.None);

        reasons.Select(r => r.Label).Should().Equal(
            "Spam", "Scam or fraud", "Offensive or abusive", "Wrong category or misleading", "Prohibited item", "Other");
    }

    // ---- Blocking -------------------------------------------------------------------------------

    [Fact]
    public async Task Block_IsKeptAndListedWithTheName()
    {
        await Blocks().Handle(new BlockUserCommand(_ravi.Id), CancellationToken.None);

        var mine = await Blocks().Handle(new GetMyBlocksQuery(), CancellationToken.None);

        mine.Should().ContainSingle().Which.Name.Should().Be("Ravi Kumar");
    }

    [Fact]
    public async Task Block_Twice_KeepsOneBlock()
    {
        await Blocks().Handle(new BlockUserCommand(_ravi.Id), CancellationToken.None);
        await Blocks().Handle(new BlockUserCommand(_ravi.Id), CancellationToken.None);

        _blocks.Should().ContainSingle();
    }

    [Fact]
    public async Task Block_Yourself_IsRefused() =>
        (await Says(() => Blocks().Handle(new BlockUserCommand(_asha.Id), CancellationToken.None))).Should().Be(BlockMessages.Self);

    [Fact]
    public async Task Unblock_RemovesTheBlock()
    {
        await Blocks().Handle(new BlockUserCommand(_ravi.Id), CancellationToken.None);

        await Blocks().Handle(new UnblockUserCommand(_ravi.Id), CancellationToken.None);

        _blocks.Should().BeEmpty();
    }

    [Fact]
    public async Task Messaging_SomebodyYouBlocked_TellsYouHowToUnblock()
    {
        _blocks.Add(new UserBlock { BlockerUserId = _asha.Id, BlockedUserId = _ravi.Id });

        (await Says(() => MessageBlocks.EnsureCanMessageAsync(_db.Object, _asha.Id, _ravi.Id, CancellationToken.None)))
            .Should().Be(BlockMessages.YouBlocked);
    }

    [Fact]
    public async Task Messaging_SomebodyWhoBlockedYou_IsRefusedWithoutSayingWhy()
    {
        _blocks.Add(new UserBlock { BlockerUserId = _ravi.Id, BlockedUserId = _asha.Id });

        (await Says(() => MessageBlocks.EnsureCanMessageAsync(_db.Object, _asha.Id, _ravi.Id, CancellationToken.None)))
            .Should().Be(BlockMessages.Blocked);
    }

    [Fact]
    public async Task Messaging_WithNoBlock_IsAllowed() =>
        await MessageBlocks.EnsureCanMessageAsync(_db.Object, _asha.Id, _ravi.Id, CancellationToken.None);

    [Fact]
    public async Task BlockCheck_SeesABlockEitherWay()
    {
        _blocks.Add(new UserBlock { BlockerUserId = _ravi.Id, BlockedUserId = _asha.Id });

        (await Blocks().Handle(new IsBlockedEitherWayQuery(_asha.Id, _ravi.Id), CancellationToken.None)).Blocked.Should().BeTrue();
        (await Blocks().Handle(new IsBlockedEitherWayQuery(_asha.Id, _admin.Id), CancellationToken.None)).Blocked.Should().BeFalse();
    }

    // ---- Super Admin ----------------------------------------------------------------------------

    private ContentReport Open(ListingArea area, ReportContentType type, Guid contentId, Guid? owner = null, Guid? reporter = null)
    {
        var report = new ContentReport
        {
            ReporterUserId = reporter ?? _asha.Id,
            Area = area,
            ContentType = type,
            ContentId = contentId,
            ReportedUserId = owner,
            Reason = ReportReason.OffensiveOrAbusive,
            CreatedAt = _now.AddHours(-1),
        };
        _reports.Add(report);
        return report;
    }

    private Task<AdminReportDto> Resolve(ContentReport report, string action, string? note = null)
    {
        As(_admin);
        return Admin().Handle(new ResolveReportCommand { Id = report.Id, Action = action, Note = note }, CancellationToken.None);
    }

    [Fact]
    public async Task Dismiss_LeavesTheContentAndSettlesEveryOpenReportOnIt()
    {
        var post = Guid.NewGuid();
        var first = Open(ListingArea.Marketplace, ReportContentType.Post, post, _ravi.Id);
        var second = Open(ListingArea.Marketplace, ReportContentType.Post, post, _ravi.Id, reporter: _admin.Id);

        var result = await Resolve(first, ReportActions.Dismiss, "Looks fine");

        result.Status.Should().Be(nameof(ReportStatus.Dismissed));
        second.Status.Should().Be(ReportStatus.Dismissed);
        first.ResolvedByUserId.Should().Be(_admin.Id);
        first.ResolutionNote.Should().Be("Looks fine");
        _areas.Verify(a => a.PauseAsync(It.IsAny<ListingArea>(), It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TakeDown_AServiceReview_HidesItAndRecountsTheRating()
    {
        var business = Guid.NewGuid();
        var rating = new Rating { Id = Guid.NewGuid(), BusinessOwnerProfileId = business, Score = 1, Comment = "Rude words" };
        _ratings.Add(rating);
        var report = Open(ListingArea.Service, ReportContentType.Review, rating.Id);

        var result = await Resolve(report, ReportActions.TakeDown);

        result.Status.Should().Be(nameof(ReportStatus.ActionTaken));
        rating.IsDeleted.Should().BeTrue();
        _reputation.Verify(r => r.RecalculateAndSaveAsync(business, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TakeDown_ABookingMessage_HidesIt()
    {
        var message = new BookingMessage { Id = Guid.NewGuid(), Body = "abuse" };
        _bookingMessages.Add(message);

        await Resolve(Open(ListingArea.Service, ReportContentType.Message, message.Id), ReportActions.TakeDown);

        message.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task TakeDown_AService_TakesItOffline()
    {
        var service = new BusinessService { Id = Guid.NewGuid(), Name = "Fake cleaning", IsActive = true };
        _services.Add(service);

        await Resolve(Open(ListingArea.Service, ReportContentType.Service, service.Id), ReportActions.TakeDown);

        service.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task TakeDown_ARentItem_PausesItInTheRentApi()
    {
        var item = Guid.NewGuid();

        var result = await Resolve(Open(ListingArea.Rent, ReportContentType.RentItem, item, _ravi.Id), ReportActions.TakeDown);

        result.Status.Should().Be(nameof(ReportStatus.ActionTaken));
        _areas.Verify(a => a.PauseAsync(ListingArea.Rent, _ravi.Id, It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == item), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TakeDown_WhenTheAreaCannotBeReached_IsMarkedForManualRemoval()
    {
        _areas.Setup(a => a.PauseAsync(It.IsAny<ListingArea>(), It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AreaUnavailableException(ListingArea.Marketplace));

        var result = await Resolve(Open(ListingArea.Marketplace, ReportContentType.Post, Guid.NewGuid(), _ravi.Id), ReportActions.TakeDown);

        result.Status.Should().Be(nameof(ReportStatus.NeedsManualRemoval));
        result.ResolutionNote.Should().Contain("by hand");
    }

    [Fact]
    public async Task TakeDown_ARentMessage_IsMarkedForManualRemoval()
    {
        var result = await Resolve(Open(ListingArea.Rent, ReportContentType.Message, Guid.NewGuid(), _ravi.Id), ReportActions.TakeDown);

        result.Status.Should().Be(nameof(ReportStatus.NeedsManualRemoval));
    }

    [Fact]
    public async Task AdminList_ShowsNamesTheReasonAndTheReportedWords()
    {
        var message = new BookingMessage { Id = Guid.NewGuid(), Body = "You idiot" };
        _bookingMessages.Add(message);
        Open(ListingArea.Service, ReportContentType.Message, message.Id, _ravi.Id);
        As(_admin);

        var list = await Admin().Handle(new GetAdminReportsQuery("Open"), CancellationToken.None);

        var row = list.Should().ContainSingle().Subject;
        row.ReporterName.Should().Be("Asha Rao");
        row.ReportedUserName.Should().Be("Ravi Kumar");
        row.Reason.Should().Be("Offensive or abusive");
        row.ContentSummary.Should().Be("You idiot");
    }

    [Fact]
    public void Resolve_AnUnknownAction_IsRefusedByTheValidator() =>
        new ResolveReportCommandValidator().Validate(new ResolveReportCommand { Id = Guid.NewGuid(), Action = "Delete" })
            .IsValid.Should().BeFalse();
}

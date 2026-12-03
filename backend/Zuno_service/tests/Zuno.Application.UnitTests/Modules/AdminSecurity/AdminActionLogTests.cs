using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.AdminSecurity;
using Zuno.Domain.Entities;

namespace Zuno.Application.UnitTests.Modules.AdminSecurity;

/// <summary>The admin action log: what a row keeps, how it reads back, and who may report to it.</summary>
public class AdminActionLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private readonly Mock<IApplicationDbContext> _db = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly List<AdminAction> _actions = [];
    private readonly List<User> _users = [];

    public AdminActionLogTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _db.Setup(d => d.AdminActions).Returns(TestDbSet.Over(_actions));
        _db.Setup(d => d.Users).Returns(TestDbSet.Over(_users));
    }

    private AdminActionLog Log() => new(_db.Object, _clock.Object, NullLogger<AdminActionLog>.Instance);

    private static AdminActionEntry Entry(string area = AdminActionAreas.Service, string action = "Approved business", string? name = "Asha Admin") =>
        new(Guid.NewGuid(), name, area, "post", "/api/v1/admin/businesses/1/approve", action, "1", 200, "10.0.0.1");

    [Fact]
    public async Task Keeps_who_what_when_and_the_result()
    {
        await Log().RecordAsync(Entry(), CancellationToken.None);

        var row = _actions.Should().ContainSingle().Subject;
        row.At.Should().Be(Now);
        row.AdminName.Should().Be("Asha Admin");
        row.Method.Should().Be("POST");
        row.Action.Should().Be("Approved business");
        row.Target.Should().Be("1");
        row.StatusCode.Should().Be(200);
        _db.Verify(d => d.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Names_the_admin_from_the_account_when_none_is_given()
    {
        var admin = new User { FirstName = "Asha", LastName = "Admin", Email = "asha@zuno.test" };
        _users.Add(admin);

        await Log().RecordAsync(Entry(name: null) with { AdminUserId = admin.Id }, CancellationToken.None);

        _actions.Single().AdminName.Should().Be("Asha Admin · asha@zuno.test");
    }

    [Fact]
    public async Task An_unknown_area_is_kept_as_Service_and_long_text_is_cut()
    {
        await Log().RecordAsync(Entry(area: "Elsewhere", action: new string('x', 500)), CancellationToken.None);

        var row = _actions.Single();
        row.Area.Should().Be(AdminActionAreas.Service);
        row.Action.Should().HaveLength(AdminActionFields.ActionMaxLength);
    }

    [Fact]
    public async Task A_log_that_cannot_be_saved_never_fails_the_request()
    {
        _db.Setup(d => d.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("database down"));

        await Log().Invoking(l => l.RecordAsync(Entry(), CancellationToken.None)).Should().NotThrowAsync();
    }

    [Fact]
    public async Task Reads_back_newest_first_by_area_search_and_page()
    {
        _actions.AddRange(
        [
            new AdminAction { At = Now.AddMinutes(-3), AdminName = "Asha", Area = AdminActionAreas.Service, Method = "POST", Path = "/a", Action = "Approved business", StatusCode = 200 },
            new AdminAction { At = Now.AddMinutes(-2), AdminName = "Asha", Area = AdminActionAreas.Rent, Method = "PUT", Path = "/b", Action = "Edited rent category", StatusCode = 200 },
            new AdminAction { At = Now.AddMinutes(-1), AdminName = "Ravi", Area = AdminActionAreas.Service, Method = "POST", Path = "/c", Action = "Refused: Rejected business", StatusCode = 403 },
        ]);
        var handler = new GetAdminActionsQueryHandler(_db.Object);

        var all = await handler.Handle(new GetAdminActionsQuery(), CancellationToken.None);
        all.Select(a => a.Path).Should().Equal("/c", "/b", "/a");
        all[0].Result.Should().Be("Refused");
        all[1].Result.Should().Be("Done");

        (await handler.Handle(new GetAdminActionsQuery(Area: AdminActionAreas.Rent), CancellationToken.None))
            .Should().ContainSingle(a => a.Path == "/b");
        (await handler.Handle(new GetAdminActionsQuery(Search: "BUSINESS"), CancellationToken.None))
            .Select(a => a.Path).Should().Equal("/c", "/a");
        (await handler.Handle(new GetAdminActionsQuery(Search: "ravi"), CancellationToken.None))
            .Should().ContainSingle(a => a.Path == "/c");
        (await handler.Handle(new GetAdminActionsQuery(Before: Now.AddMinutes(-1), Take: 1), CancellationToken.None))
            .Should().ContainSingle(a => a.Path == "/b");
    }

    [Theory]
    [InlineData(200, "Done")]
    [InlineData(204, "Done")]
    [InlineData(401, "Refused")]
    [InlineData(403, "Refused")]
    [InlineData(500, "Failed")]
    public void Says_the_result_in_a_word(int status, string result) =>
        GetAdminActionsQueryHandler.ResultOf(status).Should().Be(result);

    [Theory]
    [InlineData(0, null, false)]
    [InlineData(201, null, false)]
    [InlineData(100, "Elsewhere", false)]
    [InlineData(100, "Rent", true)]
    [InlineData(1, "", true)]
    public void The_read_is_bounded(int take, string? area, bool valid)
    {
        var result = new GetAdminActionsQueryValidator().TestValidate(new GetAdminActionsQuery(Area: area, Take: take));
        result.IsValid.Should().Be(valid);
    }

    [Theory]
    [InlineData(AdminActionAreas.Rent, true)]
    [InlineData(AdminActionAreas.Marketplace, true)]
    [InlineData(AdminActionAreas.Service, false)]
    [InlineData("Other", false)]
    public void Only_Rent_and_Marketplace_report_over_the_internal_channel(string area, bool valid)
    {
        var command = new RecordAreaAdminActionCommand { Area = area, Method = "PUT", Path = "/api/v1/admin/x", Action = "Edited", StatusCode = 200 };
        new RecordAreaAdminActionCommandValidator().TestValidate(command).IsValid.Should().Be(valid);
    }

    [Fact]
    public async Task An_area_server_cannot_choose_the_name_when_it_gives_the_account()
    {
        var admin = new User { FirstName = "Asha", LastName = "Admin", Email = "asha@zuno.test" };
        _users.Add(admin);
        var handler = new RecordAreaAdminActionCommandHandler(Log());

        await handler.Handle(new RecordAreaAdminActionCommand
        {
            AdminUserId = admin.Id, AdminEmail = "someone-else@zuno.test", Area = AdminActionAreas.Rent,
            Method = "PUT", Path = "/api/v1/admin/rental-categories/1", Action = "Edited rent category", StatusCode = 200,
        }, CancellationToken.None);

        var row = _actions.Single();
        row.AdminName.Should().Be("Asha Admin · asha@zuno.test");
        row.Area.Should().Be(AdminActionAreas.Rent);
    }
}

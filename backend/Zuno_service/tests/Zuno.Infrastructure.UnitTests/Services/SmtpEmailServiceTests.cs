using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Settings;
using Zuno.Infrastructure.Services;

namespace Zuno.Infrastructure.UnitTests.Services;

/// <summary>
/// Real emails: what each one says, that the reset link carries its token to the reset page, and
/// that a provider failure never reaches the person's request.
/// </summary>
public class SmtpEmailServiceTests
{
    private readonly FakeTransport _transport = new();
    private readonly EmailSettings _settings = new()
    {
        Provider = EmailProviders.Smtp,
        Host = "smtp.example.com",
        FromAddress = "no-reply@example.com",
        ResetPasswordUrl = "https://zuno.example/reset-password.html",
    };

    private SmtpEmailService Service() => new(_transport, Options.Create(_settings), NullLogger<SmtpEmailService>.Instance);

    [Fact]
    public async Task PasswordReset_LinksToTheResetPageWithTheToken()
    {
        await Service().SendPasswordResetEmailAsync("asha@example.com", "a.b+c/d=", CancellationToken.None);

        var email = _transport.Sent.Should().ContainSingle().Subject;
        email.To.Should().Be("asha@example.com");
        email.Subject.Should().Be("Reset your Zuno password");
        email.Text.Should().Contain("https://zuno.example/reset-password.html?token=a.b%2Bc%2Fd%3D");
        email.Html.Should().Contain("https://zuno.example/reset-password.html?token=a.b%2Bc%2Fd%3D");
        email.Text.Should().Contain("30 minutes");
    }

    [Fact]
    public async Task Welcome_GreetsByFirstName()
    {
        await Service().SendWelcomeEmailAsync("asha@example.com", "Asha", CancellationToken.None);

        _transport.Sent.Single().Text.Should().StartWith("Hi Asha,");
    }

    [Fact]
    public async Task WorkerInvitation_NamesTheBusiness()
    {
        await Service().SendWorkerInvitationEmailAsync("ravi@example.com", "Asha Home Services", CancellationToken.None);

        _transport.Sent.Single().Subject.Should().Be("Asha Home Services invited you to work with them on Zuno");
    }

    [Fact]
    public async Task HtmlIsEscaped_SoANameCannotInjectMarkup()
    {
        await Service().SendWorkerInvitationEmailAsync("ravi@example.com", "<b>Evil</b>", CancellationToken.None);

        _transport.Sent.Single().Html.Should().NotContain("<b>Evil</b>").And.Contain("&lt;b&gt;Evil&lt;/b&gt;");
    }

    [Fact]
    public async Task AProviderFailure_IsSwallowed()
    {
        _transport.Fail = true;

        var act = () => Service().SendPasswordResetEmailAsync("asha@example.com", "token", CancellationToken.None);

        await act.Should().NotThrowAsync("a failed email must never fail the request that caused it");
    }

    private sealed class FakeTransport : IMailTransport
    {
        public bool Fail { get; set; }

        public List<OutgoingEmail> Sent { get; } = [];

        public Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new System.Net.Mail.SmtpException("mailbox unavailable");
            }

            Sent.Add(email);
            return Task.CompletedTask;
        }
    }
}

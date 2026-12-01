using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.Authentication.PhoneCheck;
using Zuno.Domain.Exceptions;
using Zuno.Infrastructure.Services;

namespace Zuno.Infrastructure.UnitTests.Services;

/// <summary>
/// The real SMS sender: one call to Fast2SMS's OTP route with the key in the header, and any failure
/// told to the person the same plain way.
/// </summary>
public class Fast2SmsOtpSenderTests
{
    private const string Key = "test-key-not-real";

    private static Fast2SmsOtpSender Sender(FakeHandler handler) => new(
        new HttpClient(handler),
        Options.Create(new PhoneOtpSettings { Mode = PhoneOtpModes.Fast2Sms, Fast2SmsApiKey = Key }),
        NullLogger<Fast2SmsOtpSender>.Instance);

    [Fact]
    public async Task Sends_the_code_on_the_otp_route_with_the_key_in_the_header()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, """{"return":true,"request_id":"abc","message":["SMS sent successfully."]}""");

        await Sender(handler).SendAsync("9876543210", "482913", default);

        handler.Request!.Method.Should().Be(HttpMethod.Post);
        handler.Request.RequestUri!.ToString().Should().Be("https://www.fast2sms.com/dev/bulkV2");
        handler.Request.Headers.GetValues("authorization").Should().Equal(Key);
        using var body = JsonDocument.Parse(handler.Body!);
        body.RootElement.GetProperty("route").GetString().Should().Be("otp");
        body.RootElement.GetProperty("variables_values").GetString().Should().Be("482913");
        body.RootElement.GetProperty("numbers").GetString().Should().Be("9876543210");
        Sender(handler).ShowsCode.Should().BeFalse("a real SMS carries the code; the app never shows it");
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"return":false,"status_code":412,"message":"Invalid Authentication"}""")]
    [InlineData(HttpStatusCode.InternalServerError, "oops")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task A_refusal_or_error_tells_the_customer_no_sms_went(HttpStatusCode status, string reply)
    {
        await FluentActions.Awaiting(() => Sender(new FakeHandler(status, reply)).SendAsync("9876543210", "482913", default))
            .Should().ThrowAsync<DomainException>().WithMessage(PhoneCodes.CouldNotSend);
    }

    [Fact]
    public async Task No_answer_in_time_tells_the_customer_no_sms_went()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "{}") { Fail = new TaskCanceledException("timed out") };

        await FluentActions.Awaiting(() => Sender(handler).SendAsync("9876543210", "482913", default))
            .Should().ThrowAsync<DomainException>().WithMessage(PhoneCodes.CouldNotSend);
    }

    [Fact]
    public async Task An_unreachable_provider_tells_the_customer_no_sms_went()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "{}") { Fail = new HttpRequestException("no route") };

        await FluentActions.Awaiting(() => Sender(handler).SendAsync("9876543210", "482913", default))
            .Should().ThrowAsync<DomainException>().WithMessage(PhoneCodes.CouldNotSend);
    }

    private sealed class FakeHandler(HttpStatusCode status, string reply) : HttpMessageHandler
    {
        public Exception? Fail { get; init; }

        public HttpRequestMessage? Request { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            if (Fail is not null)
            {
                throw Fail;
            }

            return new HttpResponseMessage(status) { Content = new StringContent(reply) };
        }
    }
}

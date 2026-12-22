using ELearning.Application.Submissions;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;

namespace ELearning.UnitTests.Attempts;

/// <summary>Lịch thử lại, chế độ gửi và cấu hình email bài nộp (D-80; AC-520, AC-524).</summary>
public class SubmissionEmailTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 1, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 15)]
    [InlineData(4, 60)]
    public void Transient_failure_waits_1_5_15_60_minutes(int tries, int minutes)
    {
        var email = WithTries(tries);

        email.MarkFailed("SMTP_UNAVAILABLE", canRetry: true, Now);

        (email.Status, email.NextTryAt).Should().Be((SubmissionEmailStatus.Pending, Now.AddMinutes(minutes)));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(1, false)]
    public void Failure_is_final_after_the_last_retry_or_when_permanent(int tries, bool canRetry)
    {
        var email = WithTries(tries);

        email.MarkFailed("RECIPIENT_REJECTED", canRetry, Now);

        (email.Status, email.NextTryAt, email.CanResend).Should().Be((SubmissionEmailStatus.Failed, null, true));
    }

    [Fact]
    public void Sent_email_cannot_be_queued_again()
    {
        var email = WithTries(1);
        email.MarkSent(Now);

        email.CanResend.Should().BeFalse();
        email.Invoking(e => e.Requeue(Now)).Should().Throw<Domain.Common.DomainException>();
    }

    [Theory]
    [InlineData(null, EmailMode.Off)]
    [InlineData("", EmailMode.Off)]
    [InlineData("bật", EmailMode.Off)]
    [InlineData("OFF", EmailMode.Off)]
    [InlineData(" log ", EmailMode.Log)]
    [InlineData("smtp", EmailMode.Smtp)]
    public void Mode_falls_back_to_off(string? mode, EmailMode expected)
    {
        var options = new EmailOptions { Mode = mode, Host = "mail.test", From = "no-reply@example.test" };

        options.EffectiveMode(out var problem).Should().Be(expected);
        problem.Should().BeNull();
    }

    [Theory]
    [InlineData("", "587", "STARTTLS", "no-reply@example.test", "SMTP_HOST")]
    [InlineData("mail.test", "abc", "STARTTLS", "no-reply@example.test", "SMTP_PORT")]
    [InlineData("mail.test", "70000", "STARTTLS", "no-reply@example.test", "SMTP_PORT")]
    [InlineData("mail.test", "587", "TLS9", "no-reply@example.test", "SMTP_SECURITY")]
    [InlineData("mail.test", "587", "STARTTLS", "không phải email", "SMTP_FROM")]
    [InlineData("mail.test", "587", "STARTTLS", "", "SMTP_FROM")]
    public void Bad_smtp_settings_turn_sending_off_and_name_the_variable(string host, string port, string security, string from, string variable)
    {
        var options = new EmailOptions { Mode = "SMTP", Host = host, Port = port, Security = security, From = from, Password = "bi-mat" };

        options.EffectiveMode(out var problem).Should().Be(EmailMode.Off);
        problem.Should().Contain(variable).And.NotContain("bi-mat");
    }

    [Fact]
    public void Empty_port_and_security_use_the_defaults()
    {
        var options = new EmailOptions { Mode = "SMTP", Host = "mail.test", Port = "", Security = "", From = "no-reply@example.test", FromName = "" };

        options.TryGetSmtp(out var smtp, out _).Should().BeTrue();
        (smtp!.Port, smtp.Security, smtp.FromName, smtp.Username).Should().Be((587, SmtpSecurity.StartTls, "SClass", null));
    }

    [Theory]
    [InlineData("an.nguyen@example.test", "a***@example.test")]
    [InlineData("khong-co-a-cong", "***")]
    public void Addresses_are_masked_in_logs(string email, string masked) => SubmissionEmailService.Mask(email).Should().Be(masked);

    private static SubmissionEmail WithTries(int tries)
    {
        var email = SubmissionEmail.For(Guid.NewGuid(), Guid.NewGuid(), Now);
        typeof(SubmissionEmail).GetProperty(nameof(SubmissionEmail.Tries))!.SetValue(email, tries);
        return email;
    }
}

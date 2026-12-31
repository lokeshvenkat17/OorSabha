using System.Globalization;
using System.Text.Json.Serialization;
using Villora.Modules.Directory;
namespace Villora.Api.DirectoryContacts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ContactDraft(long ExpectedVersion, string Reason, string Category, string Institution, string OfficeLandline,
    string SourceUrl, string PublicationBasis, DateTimeOffset NextReviewAt, DateTimeOffset ExpiresAt)
{
    internal bool Valid(DateTimeOffset now) => Category is "panchayat-office" or "school-office" or "health-centre-office" or "mandal-office"
        && Institution is { Length: > 1 and <= 120 } && Institution == Institution.Trim() && Institution.Any(char.IsLetter)
        && Institution.All(c => char.IsLetter(c) || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark || c is ' ' or '-' or '.')
        // Pilot STD area, fixed-line subscriber block only. Reviewer must verify this exact office line in the source.
        && OfficeLandline is { Length: 15 } && OfficeLandline.StartsWith("+91-8577-2", StringComparison.Ordinal) && OfficeLandline[9..].All(char.IsAsciiDigit)
        && PublicationBasis == "institution-published-office-landline" && OfficialSource(SourceUrl)
        && NextReviewAt > now && NextReviewAt <= now.AddYears(1) && ExpiresAt > now && ExpiresAt <= now.AddYears(1);

    // Link only to a government source. No query, credentials, escapes, fragments or arbitrary redirects supplied as parameters.
    private static bool OfficialSource(string? raw) => raw is { Length: > 0 and <= 256 } && raw.StartsWith("https://", StringComparison.Ordinal)
        && raw[8..].All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '/' or '-' or '_')
        && Uri.TryCreate(raw, UriKind.Absolute, out var uri) && uri.HostNameType == UriHostNameType.Dns
        && (uri.Host.EndsWith(".gov.in", StringComparison.Ordinal) || uri.Host.EndsWith(".nic.in", StringComparison.Ordinal));
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ContactDecision(long ExpectedVersion, string Reason);
internal sealed record PublicContact(Guid ContactId, ContactFields Contact, DateTimeOffset ReviewedAt);
internal sealed record StaffContact(Guid ContactId, long Revision, long Version, string State, ContactFields Contact, DateTimeOffset? ReviewedAt);

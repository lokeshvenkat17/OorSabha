using System.Globalization;
using System.Text.Json.Serialization;
using Villora.Api.Hosting;
namespace Villora.Api.Community;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CreateText(Guid RequestId, string Body);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record EditText(string Body);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record FileTextReport(Guid RequestId, string Category);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ResolveTextReport(string Decision, string Reason);
internal sealed record ResourceReceipt(Guid Id);
internal sealed record TextItem(Guid Id, string Body, DateTimeOffset CreatedAt, DateTimeOffset? EditedAt, bool IsOwn, int CommentCount, int ReactionCount, bool Reacted);
internal sealed record ReportItem(Guid Id, Guid TargetId, Guid? ParentId, string Body, string Category, DateTimeOffset CreatedAt, bool Hidden);
internal sealed class TextPage(PageCursors cursors, string binding, int? limit, string? cursor)
{
    internal int Limit { get; } = limit ?? 20;
    private readonly Villora.Modules.Geography.Reading.Keyset? _key = cursor is null ? null : cursors.TryRead(cursor, binding);
    internal bool Valid => Limit is >= 1 and <= 50 && (cursor is null || _key is not null);
    internal Guid? Id => _key?.Id;
    internal DateTimeOffset Time => _key is null ? default : new(long.Parse(_key.Name, CultureInfo.InvariantCulture), TimeSpan.Zero);
    internal IResult Result<T>(List<T> rows, Func<T, DateTimeOffset> time, Func<T, Guid> id)
    {
        var more = rows.Count > Limit;
        if (more)
        {
            rows.RemoveAt(Limit);
        }
        var next = more ? cursors.Create(binding, new(time(rows[^1]).UtcTicks.ToString(CultureInfo.InvariantCulture), id(rows[^1]))) : null;
        return Results.Ok(new PagedResult<T>(rows, new(more, next)));
    }
}

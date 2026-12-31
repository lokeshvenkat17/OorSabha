using System.Text.Json.Serialization;
using Villora.Api.Identity;
using Villora.Api.Persistence;
using Villora.Modules.Community.Application;
using Villora.Modules.Geography.Reading;
using Villora.Modules.Identity.Application;
namespace Villora.Api.Community;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SelectVillageRequest([property: JsonRequired] Guid VillageId);
public sealed record SelectedVillage(Guid? VillageId);
internal sealed record ActiveVillageCodes(string[] Codes)
{
    internal static ActiveVillageCodes Read(IConfiguration config)
    {
        var section = config.GetSection("Community:ActiveVillageCodes");
        var codes = section.GetChildren().Select(c => c.Value ?? string.Empty).ToArray();
        if (!string.IsNullOrEmpty(section.Value) || codes.Length > 3 || codes.Distinct(StringComparer.Ordinal).Count() != codes.Length
            || codes.Any(c => c.Length is 0 or > 16 || !c.All(char.IsAsciiDigit)))
        {
            throw new InvalidOperationException("Community:ActiveVillageCodes must list zero to three distinct numeric LGD village codes.");
        }
        return new(codes);
    }
}
public static class VillageEndpoints
{
    public static void AddVillageSelection(this IServiceCollection services)
    {
        services.AddSingleton(sp => ActiveVillageCodes.Read(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped(sp =>
        {
            var db = sp.GetRequiredService<VilloraDbContext>();
            return new VillageSelection(db, GeographyReader.PublishedVillageIds(db, sp.GetRequiredService<PublicationScope>(),
                sp.GetRequiredService<ActiveVillageCodes>().Codes));
        });
    }
    public static void MapVillageSelection(this IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/me/village").WithTags("Community");
        group.MapGet("", GetAsync).WithName("GetSelectedVillage")
            .WithSummary("Read the signed-in account’s eligible selection, or null").Produces<SelectedVillage>().ProducesProblem(401);
        group.MapPut("", PutAsync).WithName("SelectVillage")
            .WithSummary("Select a published pilot village; cookie sessions require same-origin CSRF protection").Produces<SelectedVillage>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404);
    }
    private static async Task<IResult> GetAsync(HttpContext http, VilloraDbContext db, SessionService sessions,
        CsrfProtection csrf, VillageSelection selection, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        var auth = await SessionAuthentication.AuthenticateAsync(http, db, sessions, csrf, ct);
        return auth.Problem ?? TypedResults.Ok(new SelectedVillage(await selection.GetAsync(auth.Actor!.UserId, ct)));
    }
    private static async Task<IResult> PutAsync(SelectVillageRequest request, HttpContext http, VilloraDbContext db,
        SessionService sessions, CsrfProtection csrf, VillageSelection selection, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        var auth = await SessionAuthentication.AuthenticateAsync(http, db, sessions, csrf, ct);
        if (auth.Problem is not null)
        {
            return auth.Problem;
        }
        return await selection.SelectAsync(auth.Actor!.UserId, request.VillageId, ct)
            ? TypedResults.Ok(new SelectedVillage(request.VillageId))
            : AuthEndpoints.Problem(StatusCodes.Status404NotFound, "not_found");
    }
}

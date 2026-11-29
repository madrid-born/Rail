using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;

namespace Rail.Api.Controllers;

[ApiController]
[Route("api/fares")]
public sealed class FaresController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public Task<RouteFare[]> Catalog(CancellationToken cancellationToken) =>
        Prices(db.RoutePrices.AsNoTracking().OrderBy(price => price.RouteId)).ToArrayAsync(cancellationToken);

    [HttpGet("{routeId:int}")]
    public async Task<ActionResult<RouteFare>> Get(int routeId, CancellationToken cancellationToken)
    {
        var price = await Prices(db.RoutePrices.AsNoTracking().Where(price => price.RouteId == routeId))
            .SingleOrDefaultAsync(cancellationToken);
        return price is null ? NotFound() : price;
    }

    private static IQueryable<RouteFare> Prices(IQueryable<Models.Metro.RoutePrice> prices) =>
        prices.Select(price => new RouteFare(price.Id, price.RouteId, price.Amount, "IRR"));
}

public sealed record RouteFare(int Id, int RouteId, int Amount, string Currency);

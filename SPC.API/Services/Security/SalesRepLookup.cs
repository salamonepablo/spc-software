using Microsoft.EntityFrameworkCore;
using SPC.API.Data;

namespace SPC.API.Services.Security;

/// <summary>
/// Checks user-to-SalesRep links against the business store (the Identity store has no foreign key to it).
/// </summary>
public interface ISalesRepLookup
{
    Task<bool> IsActiveAsync(int salesRepId, CancellationToken cancellationToken = default);
}

public class SalesRepLookup : ISalesRepLookup
{
    private readonly SPCDbContext _db;

    public SalesRepLookup(SPCDbContext db)
    {
        _db = db;
    }

    public Task<bool> IsActiveAsync(int salesRepId, CancellationToken cancellationToken = default) =>
        _db.SalesReps.AnyAsync(s => s.Id == salesRepId && s.IsActive, cancellationToken);
}

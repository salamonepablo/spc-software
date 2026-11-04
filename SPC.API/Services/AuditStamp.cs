using SPC.Shared.Models;
using SPC.Shared.Security;

namespace SPC.API.Services;

/// <summary>
/// Copies the acting user and a UTC timestamp into audit fields (S6).
/// </summary>
public static class AuditStamp
{
    public static void StampCreated(this IAuditableCreation entity, ICurrentUser user, DateTime utcNow)
    {
        entity.CreatedByUserId = user.UserId;
        entity.CreatedByUserName = user.UserName;
        entity.CreatedAtUtc = utcNow;
    }

    public static void StampVoided(this IAuditableVoid entity, ICurrentUser user, DateTime utcNow)
    {
        entity.VoidedByUserId = user.UserId;
        entity.VoidedByUserName = user.UserName;
        entity.VoidedAtUtc = utcNow;
    }

    public static void StampAllocated(this PaymentAllocation allocation, ICurrentUser user, DateTime utcNow)
    {
        allocation.AllocatedByUserId = user.UserId;
        allocation.AllocatedByUserName = user.UserName;
        allocation.AllocatedAtUtc = utcNow;
    }

    public static void StampReversed(this PaymentAllocation allocation, ICurrentUser user, DateTime utcNow)
    {
        allocation.ReversedByUserId = user.UserId;
        allocation.ReversedByUserName = user.UserName;
        allocation.ReversedAtUtc = utcNow;
    }
}

namespace SPC.Shared.Models;

/// <summary>
/// Column lengths of audit user fields (match ASP.NET Core Identity user id and user name).
/// </summary>
public static class AuditFieldLengths
{
    public const int UserId = 450;

    public const int UserName = 256;
}

/// <summary>
/// Who created a record and when (UTC). Null on rows created before auditing existed.
/// </summary>
public interface IAuditableCreation
{
    string? CreatedByUserId { get; set; }

    string? CreatedByUserName { get; set; }

    DateTime? CreatedAtUtc { get; set; }
}

/// <summary>
/// Who voided a record and when (UTC). Null while the record is not voided or was voided before auditing existed.
/// </summary>
public interface IAuditableVoid
{
    string? VoidedByUserId { get; set; }

    string? VoidedByUserName { get; set; }

    DateTime? VoidedAtUtc { get; set; }
}

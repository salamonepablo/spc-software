namespace SPC.Web.Security;

/// <summary>
/// Section <c>Security:Session</c> of the Web.
/// </summary>
public sealed class WebSessionOptions
{
    public const string SectionName = "Security:Session";

    /// <summary>
    /// Idle time after which the cookie session and its stored tokens expire (sliding).
    /// </summary>
    public int IdleHours { get; set; } = 8;

    /// <summary>
    /// Upper bound for a stored token entry; the API enforces the same maximum session length.
    /// </summary>
    public int AbsoluteDays { get; set; } = 7;

    /// <summary>
    /// Lifetime of the remembered-device cookie (<c>spc_device</c>).
    /// </summary>
    public int RememberedDeviceDays { get; set; } = 30;
}

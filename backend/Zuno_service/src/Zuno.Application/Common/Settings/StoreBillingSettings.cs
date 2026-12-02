namespace Zuno.Application.Common.Settings;

/// <summary>
/// The app stores' billing for digital items bought in the apps (section <c>StoreBilling</c>).
/// Both stores require their own billing for plans and fees bought in their apps; the website keeps
/// Razorpay. Each store is off until its settings are present, and the apps then sell nothing there.
/// </summary>
public class StoreBillingSettings
{
    public const string SectionName = "StoreBilling";

    public GooglePlayBillingSettings GooglePlay { get; set; } = new();

    public AppStoreBillingSettings AppStore { get; set; } = new();
}

public class GooglePlayBillingSettings
{
    public string PackageName { get; set; } = "com.zuno.zuno";

    /// <summary>
    /// The Google Cloud service account's JSON key, with access to the app in Play Console. A secret:
    /// set in the host's environment only. Empty: Google Play billing is off.
    /// </summary>
    public string? ServiceAccountJson { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServiceAccountJson);
}

public class AppStoreBillingSettings
{
    /// <summary>On once in-app purchases exist in App Store Connect. No secret: receipts are checked against Apple's public root certificate.</summary>
    public bool Enabled { get; set; }

    public string BundleId { get; set; } = "com.zuno.zuno";

    /// <summary>
    /// Whether sandbox purchases count. Apple reviews apps with sandbox purchases, and TestFlight uses
    /// them, so this stays on; a sandbox purchase is never charged.
    /// </summary>
    public bool AllowSandbox { get; set; } = true;
}

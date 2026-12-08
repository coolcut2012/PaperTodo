namespace PaperTodo;

/// <summary>Saved surface preference, independent of the opaque semantic color palette.</summary>
public static class PaperSkins
{
    public const string Paper = "paper";
    public const string Mica = "mica";
    public const string Acrylic = "acrylic";
    public const string ClearAcrylic = "clearAcrylic";
    public const string TracingPaper = "tracingPaper";
    public const string Aero = "aero";
    public const string AuroraGlass = "auroraGlass";
    public const string Pixel = "pixel";
    public static readonly string[] All =
        { Paper, Mica, Acrylic, ClearAcrylic, TracingPaper, Aero, AuroraGlass, Pixel };
    public static bool IsValid(string? id) => id is Paper or Mica or Acrylic or ClearAcrylic or
        TracingPaper or Aero or AuroraGlass or Pixel;
    public static string Normalize(string? id) => IsValid(id) ? id! : Paper;
    // A missing field means legacy data; an explicit unknown ID means safe fallback.
    // Legacy Mica settings keep their old backdrop; other new installations default to Acrylic.
    public static string Resolve(string? skin, string? colorScheme, string? oldBackdrop) =>
        skin != null ? Normalize(skin) : colorScheme == ColorSchemes.Mica
            ? MicaBackdropTypes.Normalize(oldBackdrop) : Acrylic;
    public static string Resolve(AppState? state) =>
        Resolve(state?.PaperSkin, state?.ColorScheme, state?.MicaBackdropType);
    public static bool UsesNativeBackdrop(string? id) => id is Mica or Acrylic or ClearAcrylic or
        TracingPaper or Aero or AuroraGlass;
    public static bool IsSystemMaterial(string? id) => id is Mica or Acrylic or ClearAcrylic;
    public static bool IsDecorated(string? id) => id is TracingPaper or Aero or AuroraGlass or Pixel;
    public static bool Decorate(string? id, bool highContrast) => !highContrast && IsDecorated(id);
    // Tracing retains system Acrylic. Aero uses clear alpha without Acrylic blur.
    public static string NativeBackdrop(string? id) => id switch
    {
        Acrylic or TracingPaper or AuroraGlass => MicaBackdropTypes.Acrylic,
        Aero => NativeMicaBackdrop.AeroGlassMaterial,
        ClearAcrylic => MicaBackdropTypes.ClearAcrylic,
        _ => MicaBackdropTypes.Mica
    };
    public static string LabelKey(string id) => id switch
    {
        Mica => "MicaBackdropMica", Acrylic => "MicaBackdropAcrylic", ClearAcrylic => "MicaBackdropClearAcrylic",
        TracingPaper => "SkinTracingPaper",
        Aero => "SkinAero", AuroraGlass => "SkinAuroraGlass", Pixel => "SkinPixel", _ => "SkinPaper"
    };
}

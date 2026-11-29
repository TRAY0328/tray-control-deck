namespace TrayDeck.Core.Platform;

/// <summary>
/// v2.1.0 laser pointer: a small always-on-top red dot the deck can move with the air mouse while presenting. It is
/// click-through (it never steals focus from PowerPoint) and lives only while the deck asks for it.
/// </summary>
public interface ILaserPointer
{
    bool Supported { get; }
    bool Visible { get; }
    /// <summary>Shows the dot at the given normalised position (0–1 of the primary screen).</summary>
    OpResult Show(double x, double y, int size, string color);
    OpResult Move(double x, double y);
    OpResult Hide();
}

public sealed class UnsupportedLaserPointer : ILaserPointer
{
    public bool Supported => false;
    public bool Visible => false;
    public OpResult Show(double x, double y, int size, string color) => OpResult.Unsupported("The laser pointer needs the Windows desktop");
    public OpResult Move(double x, double y) => OpResult.Unsupported("The laser pointer needs the Windows desktop");
    public OpResult Hide() => OpResult.Success;
}

using System.Windows.Controls;

namespace Selkie.App.Views;

/// <summary>
/// Opens a keyboard-navigable action menu on an ordinary button press.
/// </summary>
public sealed class ActionButton : Button
{
    /// <inheritdoc/>
    protected override void OnClick()
    {
        base.OnClick();
        OpenMenu();
    }

    internal void OpenMenu()
    {
        if (ContextMenu is not { } menu) return;
        menu.PlacementTarget = this;
        menu.IsOpen = true;
    }
}

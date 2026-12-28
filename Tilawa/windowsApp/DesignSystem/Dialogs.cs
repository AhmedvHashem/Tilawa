using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Platform;

namespace TilawaWindows.DesignSystem;

/// <summary>Fluent ContentDialogs: the primary button sits on the left, Cancel on the right.</summary>
public static class Dialogs
{
    private static bool _isOpen;

    public static async Task<bool> Confirm(XamlRoot? root, string title, string message, string primary)
    {
        if (root == null) return false;
        var dialog = Dialog(root, title, primary);
        dialog.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        dialog.DefaultButton = ContentDialogButton.Close;
        return await Show(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>A two-way question with neither answer preselected; null when no dialog could open.</summary>
    public static async Task<bool?> Ask(XamlRoot? root, string title, string message, string yes, string no)
    {
        if (root == null || _isOpen) return null;
        var dialog = Dialog(root, title, yes);
        dialog.CloseButtonText = no;
        dialog.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        dialog.DefaultButton = ContentDialogButton.None;
        return await Show(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>Asks for a collection name; null when cancelled.</summary>
    public static async Task<string?> Name(XamlRoot? root, string title, string primary, string initial = "")
    {
        if (root == null) return null;
        var box = new TextBox { Header = L.T("Name"), Text = initial, PlaceholderText = L.T("Collection name") };
        var dialog = Dialog(root, title, primary);
        dialog.Content = box;
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.IsPrimaryButtonEnabled = initial.Trim().Length > 0;
        box.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0;
        box.Loaded += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        return await Show(dialog) == ContentDialogResult.Primary ? box.Text.Trim() : null;
    }

    internal static ContentDialog Dialog(XamlRoot root, string title, string primary) => new()
    {
        XamlRoot = root,
        Title = title,
        PrimaryButtonText = primary,
        CloseButtonText = L.T("Cancel"),
        RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        FlowDirection = (root.Content as FrameworkElement)?.FlowDirection ?? FlowDirection.LeftToRight,
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
    };

    internal static async Task<ContentDialogResult> Show(ContentDialog dialog)
    {
        // Only one dialog can be open in a window.
        if (_isOpen) return ContentDialogResult.None;
        _isOpen = true;
        try { return await dialog.ShowAsync(); }
        catch (Exception) { return ContentDialogResult.None; }
        finally { _isOpen = false; }
    }
}

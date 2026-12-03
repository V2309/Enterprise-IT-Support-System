using System;
using Avalonia.Controls;

namespace DeskPilot.Admin.Avalonia.Helpers;

/// <summary>
/// Shared helpers for selecting and reading ComboBoxItem values in Avalonia views/dialogs.
/// </summary>
public static class ComboBoxHelper
{
    public static void SelectByContent(ComboBox cmb, string target)
    {
        if (cmb.Items == null) return;
        foreach (var item in cmb.Items)
        {
            if (item is ComboBoxItem cbi &&
                string.Equals(cbi.Content?.ToString(), target, StringComparison.OrdinalIgnoreCase))
            {
                cmb.SelectedItem = cbi;
                return;
            }
        }
        if (cmb.ItemCount > 0) cmb.SelectedIndex = 0;
    }

    public static void SelectByTag(ComboBox cmb, string tag)
    {
        if (cmb.Items == null) return;
        foreach (var item in cmb.Items)
        {
            if (item is ComboBoxItem cbi &&
                (string.Equals(cbi.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(cbi.Content?.ToString(), tag, StringComparison.OrdinalIgnoreCase)))
            {
                cmb.SelectedItem = cbi;
                return;
            }
        }
        if (cmb.ItemCount > 0) cmb.SelectedIndex = 0;
    }

    public static string? GetSelectedContent(ComboBox cmb)
        => (cmb.SelectedItem as ComboBoxItem)?.Content?.ToString();

    public static string? GetSelectedTagOrContent(ComboBox cmb)
    {
        var item = cmb.SelectedItem as ComboBoxItem;
        return (item?.Tag ?? item?.Content)?.ToString();
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace GreenSwamp.Alpaca.Desktop;

// Small modal prompt: a message, an optional text box and OK/Cancel. Returns the text (or "" when no text box), null on cancel.
internal sealed class PromptWindow : Window
{
    private readonly TextBox? _input;

    public PromptWindow(string title, string message, string okText, bool withInput = false, string? initialText = null)
    {
        Title = title;
        Width = 560;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;

        var ok = new Button { Content = okText, IsDefault = true };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        ok.Click += (_, _) => Close(_input?.Text ?? string.Empty);
        cancel.Click += (_, _) => Close(null);

        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        if (withInput)
        {
            _input = new TextBox { Text = initialText };
            panel.Children.Add(_input);
        }
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { ok, cancel }
        });
        Content = panel;
    }
}

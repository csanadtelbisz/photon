using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Photon.App.Views;

public readonly record struct DialogResult(int Button, string? Text);

public partial class DialogWindow : Window
{
    private int _button = -1;

    public DialogWindow()
    {
        InitializeComponent();
    }

    public DialogWindow(string title, string message, IReadOnlyList<string> buttons, string? input = null, bool selectStem = false)
        : this()
    {
        Title = title;
        MessageText.Text = message;

        for (var i = 0; i < buttons.Count; i++)
        {
            var index = i;
            var b = new Button { Content = buttons[i], MinWidth = 80, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center };
            if (i == 0) b.Classes.Add("accent");
            b.Click += (_, _) =>
            {
                _button = index;
                Close();
            };
            ButtonRow.Children.Add(b);
        }

        if (input is not null)
        {
            Input.IsVisible = true;
            Input.Text = input;
            Opened += (_, _) =>
            {
                Input.Focus();
                if (selectStem && input.LastIndexOf('.') is > 0 and var dot)
                {
                    Input.SelectionStart = 0;
                    Input.SelectionEnd = dot;
                }
                else
                {
                    Input.SelectAll();
                }
            };
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            _button = -1;
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && ButtonRow.Children.Count > 0)
        {
            _button = 0;
            Close();
            e.Handled = true;
        }
    }

    public async Task<DialogResult> ShowAsync(Window? owner)
    {
        if (owner is null) Show();
        else await ShowDialog(owner);
        return new DialogResult(_button, Input.IsVisible ? Input.Text : null);
    }
}

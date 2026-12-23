using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ExploreMac.App.Controls;

namespace ExploreMac.App.Views;

/// <summary>ウィンドウ内に重ねて出す確認画面。続けて呼ばれたら順番に出す。</summary>
internal sealed class DialogHost : Panel
{
    private readonly SemaphoreSlim _turn = new(1, 1);
    public bool IsOpen => IsVisible;

    public DialogHost() => IsVisible = false;

    /// <returns>押されたボタンの番号とチェックの有無。Esc は最後のボタンと同じ。</returns>
    /// <param name="danger">取り返しのつかない操作。Enter で進まないよう、最後のボタンを選んでおく。</param>
    public async Task<(int Button, bool Checked)> AskAsync(string title, string message, IReadOnlyList<string> buttons, string? check = null, bool danger = false)
    {
        await _turn.WaitAsync();
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        try
        {
            var done = new TaskCompletionSource<int>();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            for (var i = 0; i < buttons.Count; i++)
            {
                var index = i;
                var button = new Button { Content = buttons[i], MinWidth = 84 }.Class(i == 0 ? "primary" : "plain");
                if (i == 0 && danger) button.Classes.Add("danger");
                button.Click += (_, _) => done.TrySetResult(index);
                row.Children.Add(button);
            }
            var heading = Ui.Text(title, 16, weight: FontWeight.SemiBold);
            var body = Ui.Text(message, 13, "TextSub");
            heading.TextWrapping = body.TextWrapping = TextWrapping.Wrap;
            body.Margin = new Thickness(0, 8, 0, 0);
            var stack = new StackPanel { Children = { heading, body } };
            var box = check is null ? null : new CheckBox { Content = check, FontSize = 13, Margin = new Thickness(0, 12, 0, 0) };
            if (box is not null) stack.Children.Add(box);
            stack.Children.Add(row);
            var card = new Border
            {
                Width = 440, Padding = new Thickness(24, 22, 24, 20), CornerRadius = new CornerRadius(12), Child = stack, BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, BoxShadow = BoxShadows.Parse("0 12 40 0 #50000000"),
            }.Res(Border.BackgroundProperty, "Raised").Res(Border.BorderBrushProperty, "Line");
            KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
            void OnKey(object? s, KeyEventArgs e)
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                done.TrySetResult(buttons.Count - 1);
            }
            card.KeyDown += OnKey;
            Children.Clear();
            Children.Add(new Border { Background = new SolidColorBrush(Colors.Black, .35) });
            Children.Add(card);
            IsVisible = true;
            row.Children[danger ? buttons.Count - 1 : 0].Focus();
            var result = await done.Task;
            return (result, box?.IsChecked == true);
        }
        finally
        {
            IsVisible = false;
            Children.Clear();
            focused?.Focus();
            _turn.Release();
        }
    }
}

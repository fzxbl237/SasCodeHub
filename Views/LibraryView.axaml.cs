using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Views;

public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();
    }

    public void FocusSearch()
    {
        var input = SearchBox.FindDescendantOfType<TextBox>();
        if (input is not null)
        {
            input.Focus();
            input.SelectAll();
        }
        else
        {
            SearchBox.Focus();
        }
    }

    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (IsInsideInteractiveChild(e.Source as Visual, sender as Visual))
        {
            return;
        }
        if (DataContext is LibraryViewModel vm && sender is Control { DataContext: PostCardViewModel card })
        {
            vm.OpenPostCommand.Execute(card);
            e.Handled = true;
        }
    }

    private static bool IsInsideInteractiveChild(Visual? source, Visual? boundary)
    {
        for (var visual = source; visual is not null && !ReferenceEquals(visual, boundary); visual = visual.GetVisualParent())
        {
            if (visual is Button or TKCode.Arc.Button)
            {
                return true;
            }
        }
        return false;
    }
}

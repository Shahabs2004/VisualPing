using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using VisualPing.ViewModels;

namespace VisualPing;

public partial class TabSettingsWindow : Window
{
    private readonly ProbeGroup _group;
    private readonly MainWindowViewModel _viewModel;
    private string _nameBeforeEdit = string.Empty;

    public TabSettingsWindow(ProbeGroup group, MainWindowViewModel viewModel)
    {
        InitializeComponent();
        _group = group;
        _viewModel = viewModel;
        DataContext = group;
        GroupCombo.ItemsSource = viewModel.TabGroups;
        _group.PropertyChanged += Group_PropertyChanged;
        Closed += (_, _) => _group.PropertyChanged -= Group_PropertyChanged;
    }

    private void Group_PropertyChanged(object? sender, PropertyChangedEventArgs eventArguments)
    {
        if (eventArguments.PropertyName == nameof(ProbeGroup.TabGroup))
        {
            _viewModel.MoveTabToGroup(_group, _group.TabGroup);
            return;
        }

        _viewModel.ApplyGroupSettingsToViewModel(_group);
    }

    private void NameBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs eventArguments)
    {
        _nameBeforeEdit = _group.Name;
    }

    private void NameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs eventArguments)
    {
        if (sender is TextBox box)
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

        if (!_viewModel.TryRenameTab(_group, _group.Name))
            _group.Name = _nameBeforeEdit;
    }

    private void Close_Click(object sender, RoutedEventArgs eventArguments)
    {
        Close();
    }
}

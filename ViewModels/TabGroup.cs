using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;

namespace VisualPing.ViewModels;

/// <summary>One tab group: a name and the tabs in it.</summary>
public sealed partial class TabGroup : ObservableObject
{
    [ObservableProperty] private string _name = "Group 1";
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private bool _isSelected;

    public ObservableCollection<ProbeGroup> Tabs { get; } = new();
}

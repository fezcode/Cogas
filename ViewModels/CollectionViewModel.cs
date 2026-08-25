using System.Windows.Input;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>A collection as the sidebar shows it: name, size, and whether it is filtering.</summary>
public sealed class CollectionViewModel : ViewModelBase
{
    public long Id { get; }

    string _name;
    public string Name { get => _name; set => this.RaiseAndSetIfChanged(ref _name, value); }

    int _count;
    public int Count
    {
        get => _count;
        set
        {
            this.RaiseAndSetIfChanged(ref _count, value);
            this.RaisePropertyChanged(nameof(CountText));
        }
    }

    public string CountText => Count.ToString();

    bool _isActive;
    public bool IsActive { get => _isActive; set => this.RaiseAndSetIfChanged(ref _isActive, value); }

    // The sidebar's context menu opens in a popup, which sits outside the row's visual
    // tree, so an ancestor binding back to the library cannot be relied on. The row
    // carries its own commands instead — the same trick GameItemViewModel uses for
    // ToggleCollectionCommand. LibraryViewModel fills these in as it builds the list.
    public ICommand? RenameCommand { get; init; }
    public ICommand? DeleteCommand { get; init; }
    public ICommand? ClearFilterCommand { get; init; }

    public CollectionViewModel(GameCollection c)
    {
        Id = c.Id;
        _name = c.Name;
        _count = c.Count;
    }
}

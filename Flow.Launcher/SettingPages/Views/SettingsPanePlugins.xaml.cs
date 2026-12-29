using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Navigation;
using CommunityToolkit.Mvvm.DependencyInjection;
using Flow.Launcher.SettingPages.ViewModels;
using Flow.Launcher.ViewModel;

namespace Flow.Launcher.SettingPages.Views;

public partial class SettingsPanePlugins
{
    private SettingsPanePluginsViewModel _viewModel = null!;
    private readonly SettingWindowViewModel _settingViewModel = Ioc.Default.GetRequiredService<SettingWindowViewModel>();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        // Sometimes the navigation is not triggered by button click,
        // so we need to reset the page type
        _settingViewModel.PageType = typeof(SettingsPanePlugins);

        // If the navigation is not triggered by button click, view model will be null again
        if (_viewModel == null)
        {
            _viewModel = Ioc.Default.GetRequiredService<SettingsPanePluginsViewModel>();
            DataContext = _viewModel;
        }
        if (!IsInitialized)
        {
            InitializeComponent();
        }
        // Closing the window can skip OnNavigatingFrom while WPF still caches the collection view.
        PropertyChangedEventManager.AddHandler(_viewModel, ViewModel_PropertyChanged, nameof(SettingsPanePluginsViewModel.FilterText));
        _ = _viewModel.CheckForUpdatesSilentlyAsync();
        base.OnNavigatedTo(e);
    }

    private void PluginListBox_Loaded(object sender, RoutedEventArgs e)
    {
        // After list is loaded, we need to clear selection to make sure all items can be mouse hovered
        // because the selected item cannot be hovered.
        if (sender is not ListBox listBox) return;
        listBox.SelectedIndex = -1;
    }

    private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        ((CollectionViewSource)FindResource("PluginCollectionView")).View.Refresh();
    }

    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        PropertyChangedEventManager.RemoveHandler(_viewModel, ViewModel_PropertyChanged, nameof(SettingsPanePluginsViewModel.FilterText));
        base.OnNavigatingFrom(e);
    }

    private void SettingsPanePlugins_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not Key.F || Keyboard.Modifiers is not ModifierKeys.Control) return;
        PluginFilterTextbox.Focus();
    }

    private void PluginCollectionView_OnFilter(object sender, FilterEventArgs e)
    {
        if (e.Item is not PluginViewModel plugin)
        {
            e.Accepted = false;
            return;
        }

        e.Accepted = _viewModel.SatisfiesFilter(plugin);
    }
}

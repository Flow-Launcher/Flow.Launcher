using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Flow.Launcher.Plugin.Explorer.ViewModels;
using Flow.Launcher.Plugin.SharedHelpers;

namespace Flow.Launcher.Plugin.Explorer.Views
{
    [INotifyPropertyChanged]
    public partial class ActionKeywordSetting
    {
        private ActionKeywordModel CurrentActionKeyword { get; }

        public string ActionKeyword
        {
            get => actionKeyword;
            set
            {
                // Set Enable to be true only when the ActionKeyword value actually changes
                if (SetProperty(ref actionKeyword, value))
                    KeywordEnabled = true;
            }
        }

        public bool KeywordEnabled
        {
            get => _keywordEnabled;
            set => _ = SetProperty(ref _keywordEnabled, value);
        }

        private string actionKeyword;
        private bool _keywordEnabled;

        private readonly Settings _settings;

        public ActionKeywordSetting(ActionKeywordModel selectedActionKeyword, Settings settings)
        {
            CurrentActionKeyword = selectedActionKeyword;
            // Initialize backing fields directly to avoid triggering the auto-enable side-effect
            actionKeyword = selectedActionKeyword.Keyword;
            _keywordEnabled = selectedActionKeyword.Enabled;

            InitializeComponent();

            TxtCurrentActionKeyword.Focus();
            _settings = settings;
        }

        private void OnDoneButtonClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ActionKeyword))
                SetProperty(ref actionKeyword, Query.GlobalPluginWildcardSign, nameof(ActionKeyword));

            if (CurrentActionKeyword.Keyword == ActionKeyword && CurrentActionKeyword.Enabled == KeywordEnabled)
            {
                DialogResult = false;
                Close();
                return;
            }

            if (ActionKeywordHelper.ContainsActionKeyword(ActionKeyword, Query.GlobalPluginWildcardSign))
                switch (CurrentActionKeyword.KeywordProperty, KeywordEnabled)
                {
                    case (Settings.ActionKeyword.FileContentSearchActionKeyword, true):
                        Main.Context.API.ShowMsgBox(Localize.plugin_explorer_globalActionKeywordInvalid());
                        return;
                    case (Settings.ActionKeyword.QuickAccessActionKeyword, true):
                        Main.Context.API.ShowMsgBox(Localize.plugin_explorer_quickaccess_globalActionKeywordInvalid());
                        return;
                }

            var otherKeywords = _settings.GetActiveKeywords(filterWildCard: true, CurrentActionKeyword.KeywordProperty);
            if (!KeywordEnabled || !ActionKeywordHelper.ContainsAnyActionKeyword(ActionKeyword, otherKeywords))
            {
                DialogResult = true;
                Close();
                return;
            }

            // The keyword is not valid, so show message
            Main.Context.API.ShowMsgBox(Localize.plugin_explorer_new_action_keyword_assigned());
        }

        private void BtnCancel_OnClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
        
        private void TxtCurrentActionKeyword_OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                DownButton.Focus();
                OnDoneButtonClick(sender, e);
                e.Handled = true;
            }
        }

    }
}

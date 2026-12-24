// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using SinePlayer.Common.BaseUI;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Misc;
using SinePlayer.Views.Dialogs.EditDefaultLinks;

namespace SinePlayer.Views.Pages.Settings;

internal sealed partial class GeneralSettingsView : BaseUserControl
{
    public GeneralSettingsViewModel ViewModel { get; } = new();

    public GeneralSettingsView()
    {
        InitializeComponent();
    }

    public void Initialize(SettingsSharedViewModel shared)
    {
        ViewModel.Initialize(shared);
    }

    private void CloseLastTabBehaviorBehaviorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int index = ((ComboBox)sender).SelectedIndex;
        List<GeneralSettingsViewModel.CloseLastTabBehaviorEntry> behaviors = ViewModel.CloseLastTabBehaviors;
        if (index < 0 || index >= behaviors.Count)
        {
            return;
        }

        AppSettingsModel.CloseLastTabBehaviorEnum behavior = behaviors[index].Behavior;
        if (AppSettingsModel.CloseLastTabBehavior != behavior)
        {
            AppSettingsModel.CloseLastTabBehavior = behavior;
        }
    }

    private void OpenMediaDefaultBehaviorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int index = ((ComboBox)sender).SelectedIndex;
        List<GeneralSettingsViewModel.OpenItemBehaviorEntry> behaviors = ViewModel.OpenMediaDefaultBehaviors;
        if (index < 0 || index >= behaviors.Count)
        {
            return;
        }

        AppSettingsModel.OpenItemBehaviorEnum behavior = behaviors[index].Behavior;
        if (AppSettingsModel.OpenMediaDefaultBehavior != behavior)
        {
            AppSettingsModel.OpenMediaDefaultBehavior = behavior;
        }
    }

    private void OpenCollectionDefaultBehaviorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int index = ((ComboBox)sender).SelectedIndex;
        List<GeneralSettingsViewModel.OpenItemBehaviorEntry> behaviors = ViewModel.OpenCollectionDefaultBehaviors;
        if (index < 0 || index >= behaviors.Count)
        {
            return;
        }

        AppSettingsModel.OpenItemBehaviorEnum behavior = behaviors[index].Behavior;
        if (AppSettingsModel.OpenCollectionDefaultBehavior != behavior)
        {
            AppSettingsModel.OpenCollectionDefaultBehavior = behavior;
        }
    }

    private void DefaultReleaseDateFormatComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int index = ((ComboBox)sender).SelectedIndex;
        List<GeneralSettingsViewModel.ReleaseDateFormatEntry> formats = ViewModel.DefaultReleaseDateFormats;
        if (index < 0 || index >= formats.Count)
        {
            return;
        }

        ReleaseDateFormatEnum format = formats[index].Format;
        if (AppSettingsModel.DefaultReleaseDateFormat != format)
        {
            AppSettingsModel.DefaultReleaseDateFormat = format;
        }
    }

    private void EditDefaultLinksButton_Click(object sender, RoutedEventArgs e)
    {
        CoroutineUtils.Run(async () =>
        {
            var dialog = new EditDefaultLinksDialog();
            await dialog.ShowAsync(ViewModel.Shared.WindowId);
        });
    }

    private void ClearAllHistoryButton_Click(object sender, RoutedEventArgs e)
    {
        CoroutineUtils.Run(() => MediaHistoryItemModel.ClearAsync());
        ViewModel.IsClearHistoryEnabled = false;
    }

    private void SaveBrowsingHistoryCheckBox_Click(object sender, RoutedEventArgs e)
    {
        bool? isChecked = ((CheckBox)sender).IsChecked;
        if (isChecked.HasValue)
        {
            AppSettingsModel.SaveBrowsingHistory = isChecked.Value;
        }
    }

    private void RestoreWindowStateCheckBox_Click(object sender, RoutedEventArgs e)
    {
        bool? isChecked = ((CheckBox)sender).IsChecked;
        if (isChecked.HasValue)
        {
            AppSettingsModel.RestoreWindowState = isChecked.Value;
        }
    }

    private void EnableSMTCCheckBox_Click(object sender, RoutedEventArgs e)
    {
        bool? isChecked = ((CheckBox)sender).IsChecked;
        if (isChecked.HasValue)
        {
            AppSettingsModel.EnableSMTC = isChecked.Value;
        }
    }

    private void ImageMemoryCacheCapacityNumberBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (double.IsNaN(args.NewValue))
        {
            return;
        }

        int value = Math.Clamp((int)args.NewValue, 0, 4096);
        if (sender.Value != value)
        {
            sender.Value = value;
            return;
        }

        ViewModel.SetImageMemoryCacheCapacity(value);
    }
}

// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using SinePlayer.Common.BaseUI;
using SinePlayer.Common.Utils;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Data.Models.Media;

namespace SinePlayer.Views.Dialogs.EditMediaInfo;

internal sealed partial class EditMediaInfoDialog : BaseContentDialog
{
    public EditMediaInfoDialogViewModel ViewModel = new();

    public EditMediaInfoDialog(IEnumerable<MediaModel> mediaItems)
    {
        InitializeComponent();

        TabSelectorBar.SelectedItem = GeneralSelectorBarItem;

        ViewModel.Initialize(mediaItems);
    }

    //
    // Lifecycle
    //

    protected override void OnStart()
    {
        base.OnStart();

        CoverImageField.WindowId = WindowId;
        CoverImageField.Changed += CoverImageField_Changed;
        CoverImageField.Initialize(ViewModel.CoverImageUri);

        BackgroundImageField.WindowId = WindowId;
        BackgroundImageField.Changed += BackgroundImageField_Changed;
        BackgroundImageField.Initialize(ViewModel.BackgroundImageUri);

        ViewModel.TagSuggestionInsertedLiveData.Observe(this, _ =>
        {
            TagTextBox.Focus(FocusState.Programmatic);
            TagTextBox.SelectionStart = TagTextBox.Text.Length;
        });
    }

    //
    // Events
    //

    private void TabSelectorBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        bool showImages = sender.SelectedItem == ImagesSelectorBarItem;
        GeneralTabGrid.Visibility = showImages ? Visibility.Collapsed : Visibility.Visible;
        ImagesTabGrid.Visibility = showImages ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DoneButton_Click(object sender, RoutedEventArgs args)
    {
        CoroutineUtils.Run(async () =>
        {
            await ViewModel.Save();
            Hide();
        });
    }

    private void CancelButton_Click(object sender, RoutedEventArgs args)
    {
        Hide();
    }

    private void OnShowTagInfoButtonClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.IsTagInfoBarOpen = !ViewModel.IsTagInfoBarOpen;
    }

    private void OnTagInfoBarCloseButtonClicked(Microsoft.UI.Xaml.Controls.InfoBar sender, object args)
    {
        ViewModel.IsTagInfoBarOpen = false;
    }

    private void Title1TextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SetTitle1(((TextBox)sender).Text);
    }

    private void Title2TextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SetTitle2(((TextBox)sender).Text);
    }

    private void DescriptionTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SetDescription(((TextBox)sender).Text);
    }

    private void RatingTextBox_BeforeTextChanging(TextBox sender, TextBoxBeforeTextChangingEventArgs args)
    {
        string text = args.NewText;
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        if (!RatingRegex().IsMatch(text))
        {
            args.Cancel = true;
        }
    }

    private void RatingTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SetRating(((TextBox)sender).Text);
    }

    private void RatingPercentageCheckBox_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SetRatingPercentageEnabled(((CheckBox)sender).IsChecked ?? false);
    }

    private void ReleaseDatePicker_DateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        ViewModel.SetReleaseDate(sender.Date);
    }

    private void TagTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SetTags(((TextBox)sender).Text);
    }

    private void TagDiffModeCheckBox_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SetTagDiffMode(((CheckBox)sender).IsChecked == true);
    }

    private void ResetPlayerSettingsCheckBox_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SetResetPlayerSettings(((CheckBox)sender).IsChecked == true);
    }

    private void LinksTipButton_Click(object sender, RoutedEventArgs e)
    {
        CoroutineUtils.Run(() => ThirdPartyLauncher.OpenDocument("LinkExpression.html"));
    }

    private void CoverImageField_Changed(object? sender, EventArgs e)
    {
        ViewModel.SetCoverImage(CoverImageField.PendingFilePath);
    }

    private void BackgroundImageField_Changed(object? sender, EventArgs e)
    {
        ViewModel.SetBackgroundImage(BackgroundImageField.PendingFilePath);
    }

    private void OpenMetadataFolderButton_Click(object sender, RoutedEventArgs e)
    {
        CoroutineUtils.Run(ViewModel.OpenMetadataFolder);
    }

    //
    // Misc
    //

    private string GetChangedLabel(string label, bool changed)
    {
        return changed ? label + " *" : label;
    }

    [GeneratedRegex(@"^\d*\.?\d*$")]
    private static partial Regex RatingRegex();
}

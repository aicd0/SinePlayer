// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using Microsoft.UI.Xaml;

using SinePlayer.Common.BaseUI;
using SinePlayer.Common.Utils;
using SinePlayer.Core.Common.Utils;

namespace SinePlayer.Views.Dialogs.EditDefaultLinks;

internal sealed partial class EditDefaultLinksDialog : BaseContentDialog
{
    public EditDefaultLinksDialogViewModel ViewModel { get; } = new();

    public EditDefaultLinksDialog()
    {
        InitializeComponent();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Save();
        Hide();
    }

    private void LinksTipButton_Click(object sender, RoutedEventArgs e)
    {
        CoroutineUtils.Run(() => ThirdPartyLauncher.OpenDocument("LinkExpression.html"));
    }
}

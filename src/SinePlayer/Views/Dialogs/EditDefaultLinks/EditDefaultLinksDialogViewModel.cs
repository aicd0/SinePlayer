// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Data.Models.Misc;

namespace SinePlayer.Views.Dialogs.EditDefaultLinks;

internal partial class EditDefaultLinksDialogViewModel
{
    public LinksModel Links { get; }

    public EditDefaultLinksDialogViewModel()
    {
        Links = LinksModel.FromJsonModel(AppSettingsModel.DefaultLinks.ToJsonModel());
    }

    public void Save()
    {
        AppSettingsModel.DefaultLinks = Links;
    }
}

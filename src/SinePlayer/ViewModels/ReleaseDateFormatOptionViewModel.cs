// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.ComponentModel;

using SinePlayer.Common.BaseUI;
using SinePlayer.Data.Models.Media;

namespace SinePlayer.ViewModels;

internal partial class ReleaseDateFormatOptionViewModel(ReleaseDateFormatEnum format) : BaseViewModel, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public ReleaseDateFormatEnum Format { get; } = format;

    private string _text = string.Empty;
    public string Text
    {
        get => _text;
        set
        {
            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }
}

// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

using SinePlayer.Common.Localization;
using SinePlayer.Core.Common.Utils;
using SinePlayer.Core.Imaging;
using SinePlayer.Data.Models.Media;
using SinePlayer.Data.Models.Misc;

namespace SinePlayer.Views.Pages.Settings;

internal partial class GeneralSettingsViewModel : INotifyPropertyChanged
{
    private const string TAG = nameof(GeneralSettingsViewModel);
    private const long MEGABYTE = 1024L * 1024L;

    public event PropertyChangedEventHandler? PropertyChanged;

    private SettingsSharedViewModel _shared = new();
    public SettingsSharedViewModel Shared
    {
        get => _shared;
        private set
        {
            _shared = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Shared)));
        }
    }

    private List<CloseLastTabBehaviorEntry> _closeLastTabBehaviors = [];
    public List<CloseLastTabBehaviorEntry> CloseLastTabBehaviors
    {
        get => _closeLastTabBehaviors;
        set
        {
            _closeLastTabBehaviors = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CloseLastTabBehaviors)));
        }
    }

    private int _closeLastTabBehaviorIndex = 0;
    public int CloseLastTabBehaviorIndex
    {
        get => _closeLastTabBehaviorIndex;
        set
        {
            _closeLastTabBehaviorIndex = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CloseLastTabBehaviorIndex)));
        }
    }

    private List<OpenItemBehaviorEntry> _openMediaDefaultBehaviors = [];
    public List<OpenItemBehaviorEntry> OpenMediaDefaultBehaviors
    {
        get => _openMediaDefaultBehaviors;
        set
        {
            _openMediaDefaultBehaviors = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OpenMediaDefaultBehaviors)));
        }
    }

    private int _openMediaDefaultBehaviorIndex = 0;
    public int OpenMediaDefaultBehaviorIndex
    {
        get => _openMediaDefaultBehaviorIndex;
        set
        {
            _openMediaDefaultBehaviorIndex = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OpenMediaDefaultBehaviorIndex)));
        }
    }

    private List<OpenItemBehaviorEntry> _openCollectionDefaultBehaviors = [];
    public List<OpenItemBehaviorEntry> OpenCollectionDefaultBehaviors
    {
        get => _openCollectionDefaultBehaviors;
        set
        {
            _openCollectionDefaultBehaviors = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OpenCollectionDefaultBehaviors)));
        }
    }

    private int _openCollectionDefaultBehaviorIndex = 0;
    public int OpenCollectionDefaultBehaviorIndex
    {
        get => _openCollectionDefaultBehaviorIndex;
        set
        {
            _openCollectionDefaultBehaviorIndex = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OpenCollectionDefaultBehaviorIndex)));
        }
    }

    private List<ReleaseDateFormatEntry> _defaultReleaseDateFormats = [];
    public List<ReleaseDateFormatEntry> DefaultReleaseDateFormats
    {
        get => _defaultReleaseDateFormats;
        set
        {
            _defaultReleaseDateFormats = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DefaultReleaseDateFormats)));
        }
    }

    private int _defaultReleaseDateFormatIndex = 0;
    public int DefaultReleaseDateFormatIndex
    {
        get => _defaultReleaseDateFormatIndex;
        set
        {
            _defaultReleaseDateFormatIndex = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DefaultReleaseDateFormatIndex)));
        }
    }

    private bool _isClearHistoryEnabled = false;
    public bool IsClearHistoryEnabled
    {
        get => _isClearHistoryEnabled;
        set
        {
            _isClearHistoryEnabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsClearHistoryEnabled)));
        }
    }

    private bool _saveBrowsingHistory = false;
    public bool SaveBrowsingHistory
    {
        get => _saveBrowsingHistory;
        set
        {
            _saveBrowsingHistory = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SaveBrowsingHistory)));
        }
    }

    private bool _restoreWindowState = false;
    public bool RestoreWindowState
    {
        get => _restoreWindowState;
        set
        {
            _restoreWindowState = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RestoreWindowState)));
        }
    }

    private bool _enableSMTC = false;
    public bool EnableSMTC
    {
        get => _enableSMTC;
        set
        {
            _enableSMTC = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EnableSMTC)));
        }
    }

    private int _imageMemoryCacheCapacity = 0;
    public int ImageMemoryCacheCapacity
    {
        get => _imageMemoryCacheCapacity;
        set
        {
            _imageMemoryCacheCapacity = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ImageMemoryCacheCapacity)));
        }
    }

    public void Initialize(SettingsSharedViewModel shared)
    {
        Shared = shared;
        Shared.UpdateStarted += Update;
    }

    private void Update()
    {
        UpdateCloseLastTabBehavior();
        UpdateOpenItemBehaviors();
        UpdateDefaultReleaseDateFormat();
        RestoreWindowState = AppSettingsModel.RestoreWindowState;
        EnableSMTC = AppSettingsModel.EnableSMTC;
        ImageMemoryCacheCapacity = (int)(AppSettingsModel.ImageMemoryCacheCapacity / MEGABYTE);
        CoroutineUtils.Run(UpdateHistory);
    }

    public void SetImageMemoryCacheCapacity(int megabytes)
    {
        if (megabytes == ImageMemoryCacheCapacity)
        {
            return;
        }

        ImageMemoryCacheCapacity = megabytes;

        long bytes = megabytes * MEGABYTE;
        AppSettingsModel.ImageMemoryCacheCapacity = bytes;
        ImageLoader.SetMemoryCacheCapacity(bytes);
    }

    private void UpdateCloseLastTabBehavior()
    {
        AppSettingsModel.CloseLastTabBehaviorEnum behavior = AppSettingsModel.CloseLastTabBehavior;
        List<CloseLastTabBehaviorEntry> entries = [
            new(AppSettingsModel.CloseLastTabBehaviorEnum.CloseWindow),
            new(AppSettingsModel.CloseLastTabBehaviorEnum.OpenHomePage),
        ];
        int selectedIndex = -1;
        for (int i = 0; i < entries.Count; i++)
        {
            if (behavior == entries[i].Behavior)
            {
                selectedIndex = i;
                break;
            }
        }

        if (selectedIndex < 0)
        {
            selectedIndex = 0;
        }

        CloseLastTabBehaviors = entries;
        CloseLastTabBehaviorIndex = selectedIndex;
    }

    private void UpdateOpenItemBehaviors()
    {
        List<OpenItemBehaviorEntry> entries = [
            new(AppSettingsModel.OpenItemBehaviorEnum.OpenInCurrentTab),
            new(AppSettingsModel.OpenItemBehaviorEnum.OpenInNewTab),
            new(AppSettingsModel.OpenItemBehaviorEnum.OpenInLastActiveTab),
        ];
        OpenMediaDefaultBehaviors = entries;
        OpenMediaDefaultBehaviorIndex = GetOpenItemBehaviorIndex(entries, AppSettingsModel.OpenMediaDefaultBehavior);
        OpenCollectionDefaultBehaviors = entries;
        OpenCollectionDefaultBehaviorIndex = GetOpenItemBehaviorIndex(entries, AppSettingsModel.OpenCollectionDefaultBehavior);

        static int GetOpenItemBehaviorIndex(List<OpenItemBehaviorEntry> entries, AppSettingsModel.OpenItemBehaviorEnum behavior)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (behavior == entries[i].Behavior)
                {
                    return i;
                }
            }

            return 0;
        }
    }

    private void UpdateDefaultReleaseDateFormat()
    {
        List<ReleaseDateFormatEntry> entries = [
            new(ReleaseDateFormatEnum.Short),
            new(ReleaseDateFormatEnum.Long),
            new(ReleaseDateFormatEnum.Year),
        ];
        ReleaseDateFormatEnum format = AppSettingsModel.DefaultReleaseDateFormat;
        int selectedIndex = entries.FindIndex(entry => entry.Format == format);
        DefaultReleaseDateFormats = entries;
        DefaultReleaseDateFormatIndex = selectedIndex >= 0 ? selectedIndex : 0;
    }

    private async Task UpdateHistory()
    {
        bool hasHistory = !await MediaHistoryItemModel.IsEmptyAsync();
        bool saveBrowsingHistory = AppSettingsModel.SaveBrowsingHistory;

        IsClearHistoryEnabled = hasHistory;
        SaveBrowsingHistory = saveBrowsingHistory;
    }

    //
    // Types
    //

    public class CloseLastTabBehaviorEntry(AppSettingsModel.CloseLastTabBehaviorEnum behavior)
    {
        public AppSettingsModel.CloseLastTabBehaviorEnum Behavior => behavior;

        public string Name
        {
            get
            {
                return behavior switch
                {
                    AppSettingsModel.CloseLastTabBehaviorEnum.CloseWindow => StringResourceProvider.Instance.CloseWindow,
                    AppSettingsModel.CloseLastTabBehaviorEnum.OpenHomePage => StringResourceProvider.Instance.OpenHomePage,
                    _ => throw new InvalidEnumArgumentException(nameof(Behavior)),
                };
            }
        }
    }

    public class ReleaseDateFormatEntry(ReleaseDateFormatEnum format)
    {
        public ReleaseDateFormatEnum Format => format;

        public string Name => ReleaseDateFormatEnumExt.Format(DateTime.Now, format);
    }

    public class OpenItemBehaviorEntry(AppSettingsModel.OpenItemBehaviorEnum behavior)
    {
        public AppSettingsModel.OpenItemBehaviorEnum Behavior => behavior;

        public string Name
        {
            get
            {
                return behavior switch
                {
                    AppSettingsModel.OpenItemBehaviorEnum.OpenInCurrentTab => StringResourceProvider.Instance.OpenInCurrentTab,
                    AppSettingsModel.OpenItemBehaviorEnum.OpenInNewTab => StringResourceProvider.Instance.OpenInNewTab,
                    AppSettingsModel.OpenItemBehaviorEnum.OpenInLastActiveTab => StringResourceProvider.Instance.OpenInLastActiveTab,
                    _ => throw new InvalidEnumArgumentException(nameof(Behavior)),
                };
            }
        }
    }
}

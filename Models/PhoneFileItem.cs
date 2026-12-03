using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace phonetolinux.Models;

public partial class PhoneFileItem : ObservableObject
{
    public string Name { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormattedSize))]
    private long _sizeBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormattedLastModified))]
    private DateTimeOffset? _lastModified;

    public string Icon => IsDirectory ? "📁" : "📄";
    public string FormattedSize => IsDirectory ? "-" : FormatBytes(SizeBytes);
    public string FormattedLastModified => LastModified.HasValue
        ? LastModified.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
        : "-";

    private static string FormatBytes(long bytes)
    {
        string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
        int counter = 0;
        decimal number = bytes;
        while (counter < suffixes.Length - 1 && Math.Round(number / 1024) >= 1)
        {
            number /= 1024;
            counter++;
        }
        return $"{number:n1} {suffixes[counter]}";
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HeliumNavigator
{
    public sealed class GameRow : INotifyPropertyChanged
    {
        internal NavigatorProjectedRow Projection { get; }
        public GameRow() : this(new NavigatorProjectedRow()) { }

        internal GameRow(NavigatorProjectedRow projection) { Projection = projection; }

        public Guid Id { get => Projection.Id; set => Projection.Id = value; }
        public string Name { get => Projection.Name; set => Projection.Name = value; }
        public string Group { get => Projection.Group; set => Projection.Group = value; }
        public NavigatorGroupIdentity GroupIdentity { get => Projection.GroupIdentity; set => Projection.GroupIdentity = value; }
        public string Key { get => Projection.Key; set => Projection.Key = value; }
        public string IconPath { get => Projection.IconPath; set => Projection.IconPath = value; }
        public long ActivityTicks { get => Projection.ActivityTicks; set => Projection.ActivityTicks = value; }
        public long GroupOrder { get => Projection.GroupOrder; set => Projection.GroupOrder = value; }
        public ulong? SortValue { get => Projection.SortValue; set => Projection.SortValue = value; }
        public string SortText { get => Projection.SortText; set => Projection.SortText = value; }
        public Brush CompletionStatusBrush { get; private set; }

        internal bool ApplyCompletionStatus(Guid id, Dictionary<Guid, Brush> brushes)
        {
            Projection.CompletionStatusId = id;
            brushes.TryGetValue(id, out var brush);
            if (ReferenceEquals(CompletionStatusBrush, brush)) return false;
            CompletionStatusBrush = brush;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CompletionStatusBrush)));
            return true;
        }

        internal void RefreshCompletionStatusBrush(Dictionary<Guid, Brush> brushes) =>
            ApplyCompletionStatus(Projection.CompletionStatusId, brushes);

        private bool isContextTarget;
        public bool IsContextTarget
        {
            get => isContextTarget;
            internal set
            {
                if (isContextTarget == value) return;
                isContextTarget = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsContextTarget)));
            }
        }
        public bool IsInstalled { get => Projection.IsInstalled; set { if (Projection.IsInstalled == value) return; Projection.IsInstalled = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsInstalled))); } }
        public bool Favorite { get => Projection.Favorite; set { if (Projection.Favorite == value) return; Projection.Favorite = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Favorite))); } }
        public event PropertyChangedEventHandler PropertyChanged;
        public ImageSource Icon => IconCache.Load(IconPath);
    }
    internal static class IconCache
    {
        private const int MaxIconPixels = 40; // Compact icon at 200% DPI.
        private static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();
        internal static ImageSource Load(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (cache.TryGetValue(path, out var image)) return image;
            try {
                // Local files only, decoded at visible-row size. No online requests.
                if (!Path.IsPathRooted(path) || !File.Exists(path)) return null;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                    var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                    int width = frame.PixelWidth, height = frame.PixelHeight;
                    stream.Position = 0;
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    if (width >= height && width > MaxIconPixels) bitmap.DecodePixelWidth = MaxIconPixels;
                    else if (height > MaxIconPixels) bitmap.DecodePixelHeight = MaxIconPixels;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    image = bitmap;
                }
            } catch { image = null; }
            if (cache.Count >= 512) cache.Clear();
            // Failed decodes may be temporary (download/write in progress). Retry on the next request.
            if (image != null) cache[path] = image;
            return image;
        }
    }
}

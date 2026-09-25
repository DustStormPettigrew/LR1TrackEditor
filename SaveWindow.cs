using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LR1TrackEditor
{
    public sealed class SaveWindow : Window
    {
        private readonly IReadOnlyList<TrackSavePlanItem> m_items;
        private readonly Button m_saveButton;

        internal bool SaveRequested { get; private set; }
        internal IReadOnlyList<TrackSavePlanItem> SelectedItems =>
            m_items.Where(item => item.CanWrite && item.IsSelected).ToArray();

        internal SaveWindow(IReadOnlyList<TrackSavePlanItem> items)
        {
            m_items = items ?? Array.Empty<TrackSavePlanItem>();
            Title = "Save changed native files";
            Width = 820;
            Height = 560;
            MinWidth = 620;
            MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var list = new StackPanel { Spacing = 8 };
            foreach (TrackSavePlanItem item in m_items) list.Children.Add(BuildItem(item));

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Margin = new Thickness(0, 12, 0, 0)
            };
            m_saveButton = new Button { Content = "Save selected", MinWidth = 110 };
            var cancel = new Button { Content = "Cancel", MinWidth = 80 };
            m_saveButton.Click += (_, _) =>
            {
                SaveRequested = true;
                Close();
            };
            cancel.Click += (_, _) => Close();
            buttons.Children.Add(m_saveButton);
            buttons.Children.Add(cancel);

            var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(16) };
            root.Children.Add(new TextBlock
            {
                Text = "Review the dirty native files below. Every selected candidate is generated and reloaded before any destination is replaced.",
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            });
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);
            Grid.SetRow(buttons, 2);
            root.Children.Add(buttons);
            Content = root;
            UpdateSaveEnabled();
        }

        private Control BuildItem(TrackSavePlanItem item)
        {
            var check = new CheckBox
            {
                Content = item.Format + " — " + DisplayName(item.DestinationPath),
                IsChecked = item.IsSelected,
                IsEnabled = item.CanWrite,
                FontWeight = FontWeight.SemiBold
            };
            check.Click += (_, _) =>
            {
                item.IsSelected = check.IsChecked == true;
                UpdateSaveEnabled();
            };

            var details = new StackPanel { Spacing = 2, Margin = new Thickness(24, 4, 0, 0) };
            details.Children.Add(Detail("Source", item.SourcePath));
            details.Children.Add(Detail("Destination", item.DestinationPath));
            details.Children.Add(Detail("Write capability", item.WriteCapability));
            details.Children.Add(Detail("Operation", item.Operation));

            var content = new StackPanel();
            content.Children.Add(check);
            content.Children.Add(details);
            return new Border
            {
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10),
                Child = content
            };
        }

        private static TextBlock Detail(string name, string value) => new TextBlock
        {
            Text = name + ": " + (string.IsNullOrWhiteSpace(value) ? "(none)" : value),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11
        };

        private static string DisplayName(string path) => string.IsNullOrWhiteSpace(path)
            ? "destination required"
            : System.IO.Path.GetFileName(path);

        private void UpdateSaveEnabled()
        {
            if (m_saveButton != null) m_saveButton.IsEnabled = m_items.Any(item => item.CanWrite && item.IsSelected);
        }
    }
}

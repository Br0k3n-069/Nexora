using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using NEXORA.Models;
using NEXORA.Services;

namespace NEXORA
{
    public partial class MainWindow
    {
        private readonly SubscriptionClient _subscriptionClient = new SubscriptionClient();

        private void AddSubscription_Click(object sender, RoutedEventArgs e)
        {
            AddSubscriptionAsync();
        }

        private void OpenNotifications_Click(object sender, RoutedEventArgs e)
        {
            var window = new Window
            {
                Owner = this, Title = "NEXORA notifications", Width = 560, Height = 470,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = new SolidColorBrush(Color.FromRgb(22, 28, 31)),
                Foreground = Brushes.White
            };
            var root = new DockPanel { Margin = new Thickness(16) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var markRead = new Button { Content = "Mark all read", Margin = new Thickness(0, 0, 8, 0) };
            markRead.Click += (s, args) => { _notificationStore.MarkAllRead(); RefreshNotificationButton(); };
            var clear = new Button { Content = "Clear all", Margin = new Thickness(0, 0, 8, 0) };
            clear.Click += (s, args) => { _notificationStore.Clear(); RefreshNotificationButton(); };
            var close = new Button { Content = "Close" };
            close.Click += (s, args) => window.Close();
            actions.Children.Add(markRead); actions.Children.Add(clear); actions.Children.Add(close);
            DockPanel.SetDock(actions, Dock.Bottom);
            root.Children.Add(actions);
            var list = new ListBox
            {
                ItemsSource = _notificationStore.Items,
                DisplayMemberPath = "DisplayText",
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 14)
            };
            root.Children.Add(list);
            window.Content = root;
            window.ShowDialog();
        }

        private void RefreshNotificationButton()
        {
            if (NotificationButton == null || _notificationStore == null) return;
            var count = _notificationStore.UnreadCount;
            NotificationButton.Content = count > 0 ? "Notifications (" + count + ")" : "Notifications";
        }

        private void AddNotification(string title, string message)
        {
            _notificationStore.Add(title, message);
            RefreshNotificationButton();
        }

        private async void AddSubscriptionAsync()
        {
            var url = SubscriptionUrlBox.Text.Trim();
            if (url.Length == 0) return;
            try
            {
                SubscriptionStatusText.Text = "Downloading subscription...";
                var source = new SubscriptionSource { Url = url, Name = GetSourceName(url) };
                var data = await _subscriptionClient.DownloadAsync(url);
                source.Nodes = SubscriptionParser.ParseText(data, source.Id);
                source.LastUpdatedAt = DateTime.UtcNow;
                if (source.Nodes.Count == 0)
                {
                    MessageBox.Show(this, "No supported server links were found in this response.", "NEXORA", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _subscriptionStore.AddSource(source);
                AddNotification("Subscription added", source.Name + " · " + source.Nodes.Count + " nodes imported.");
                SubscriptionUrlBox.Clear();
                SubscriptionsList.SelectedItem = source;
                SubscriptionStatusText.Text = "Imported " + source.Nodes.Count + " nodes.";
            }
            catch (Exception ex)
            {
                SubscriptionStatusText.Text = "Import failed.";
                AddNotification("Subscription import failed", ex.Message);
                MessageBox.Show(this, ex.Message, "Subscription import", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void UpdateSubscription_Click(object sender, RoutedEventArgs e)
        {
            var source = SubscriptionsList.SelectedItem as SubscriptionSource;
            if (source == null || string.IsNullOrWhiteSpace(source.Url)) return;
            try
            {
                SubscriptionStatusText.Text = "Updating...";
                var data = await _subscriptionClient.DownloadAsync(source.Url);
                var nodes = SubscriptionParser.ParseText(data, source.Id);
                if (nodes.Count == 0) throw new InvalidOperationException("No supported server links found.");
                _subscriptionStore.ReplaceNodes(source, nodes);
                AddNotification("Subscription updated", source.Name + " · " + nodes.Count + " nodes.");
                SubscriptionsList.Items.Refresh();
                SubscriptionNodesList.ItemsSource = _subscriptionStore.Nodes.Where(n => n.SourceId == source.Id).ToList();
                SubscriptionStatusText.Text = "Updated " + nodes.Count + " nodes.";
            }
            catch (Exception ex)
            {
                source.LastError = ex.Message;
                _subscriptionStore.Save();
                AddNotification("Subscription update failed", source.Name + " · " + ex.Message);
                SubscriptionStatusText.Text = "Update failed: " + ex.Message;
                MessageBox.Show(this, ex.Message, "Subscription update", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void UpdateAllSubscriptions_Click(object sender, RoutedEventArgs e)
        {
            var sources = _subscriptionStore.Sources
                .Where(source => !string.IsNullOrWhiteSpace(source.Url))
                .ToList();
            if (sources.Count == 0)
            {
                MessageBox.Show(this, "There are no URL subscriptions to update.", "NEXORA", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var updated = 0;
            var failed = 0;
            SubscriptionStatusText.Text = "Updating " + sources.Count + " subscription(s)...";

            foreach (var source in sources)
            {
                try
                {
                    var data = await _subscriptionClient.DownloadAsync(source.Url);
                    var nodes = SubscriptionParser.ParseText(data, source.Id);
                    if (nodes.Count == 0)
                        throw new InvalidOperationException("No supported server links found in the response.");

                    _subscriptionStore.ReplaceNodes(source, nodes);
                    updated++;
                }
                catch (Exception ex)
                {
                    source.LastError = ex.Message;
                    _subscriptionStore.Save();
                    failed++;
                }
            }

            SubscriptionsList.Items.Refresh();
            var summary = "Updated: " + updated + "; failed: " + failed + ".";
            SubscriptionStatusText.Text = summary;
            AddNotification("Subscription refresh finished", summary);
            if (SubscriptionsList.SelectedItem is SubscriptionSource selected)
                SubscriptionNodesList.ItemsSource = _subscriptionStore.Nodes.Where(node => node.SourceId == selected.Id).ToList();

            MessageBox.Show(this, summary, "NEXORA subscription refresh", MessageBoxButton.OK,
                failed == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void ImportConfig_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Import VPN configuration",
                Filter = "VPN configurations|*.ovpn;*.conf;*.txt;*.json|All files|*.*",
                Multiselect = true
            };
            if (dialog.ShowDialog(this) != true) return;

            var source = new SubscriptionSource { Name = "Local import " + DateTime.Now.ToString("yyyy-MM-dd") };
            try
            {
                foreach (var path in dialog.FileNames)
                {
                    var ext = Path.GetExtension(path).ToLowerInvariant();
                    if (ext == ".txt" || ext == ".json")
                        source.Nodes.AddRange(SubscriptionParser.ParseText(_subscriptionClient.ReadConfigFile(path), source.Id));
                    else
                        source.Nodes.Add(_subscriptionClient.ImportConfigFile(path, source.Id));
                }

                if (source.Nodes.Count == 0)
                {
                    MessageBox.Show(this, "No supported configuration was found.", "NEXORA", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                _subscriptionStore.AddSource(source);
                AddNotification("Configurations imported", source.Nodes.Count + " local configuration(s) imported.");
                SubscriptionsList.SelectedItem = source;
                SubscriptionStatusText.Text = "Imported " + source.Nodes.Count + " configuration(s).";
            }
            catch (Exception ex)
            {
                foreach (var node in source.Nodes.Where(n => !string.IsNullOrWhiteSpace(n.ConfigFile)))
                {
                    try { if (File.Exists(node.ConfigFile)) File.Delete(node.ConfigFile); }
                    catch { /* Keep the original import error visible. */ }
                }
                MessageBox.Show(this, "Import failed: " + ex.Message, "Configuration import", MessageBoxButton.OK, MessageBoxImage.Warning);
                SubscriptionStatusText.Text = "Configuration import failed.";
            }
        }

        private void RemoveSubscription_Click(object sender, RoutedEventArgs e)
        {
            var source = SubscriptionsList.SelectedItem as SubscriptionSource;
            if (source == null) return;
            if (MessageBox.Show(this, "Remove this source and all its nodes?", "NEXORA", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _subscriptionStore.RemoveSource(source);
            AddNotification("Subscription removed", source.Name + " and its imported nodes were removed.");
            SubscriptionNodesList.ItemsSource = _subscriptionStore.Nodes;
            SubscriptionStatusText.Text = "Source removed.";
        }

        private void SubscriptionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var source = SubscriptionsList.SelectedItem as SubscriptionSource;
            if (source == null)
                SubscriptionNodesList.ItemsSource = _subscriptionStore.Nodes;
            else
                SubscriptionNodesList.ItemsSource = _subscriptionStore.Nodes.Where(n => n.SourceId == source.Id).ToList();
            if (source != null)
                SubscriptionStatusText.Text = source.Nodes.Count + " nodes · " +
                    (source.LastUpdatedAt.HasValue ? source.LastUpdatedAt.Value.ToLocalTime().ToString("g") : "Not refreshed yet");
        }

        private void ExportLinks_Click(object sender, RoutedEventArgs e)
        {
            PreviewExport("Subscription links", SubscriptionExporter.ExportLinks(_subscriptionStore.Sources.ToArray()), "Text files|*.txt");
        }

        private void ExportJson_Click(object sender, RoutedEventArgs e)
        {
            PreviewExport("Subscription JSON", SubscriptionExporter.ExportJson(_subscriptionStore.Sources.ToArray()), "JSON files|*.json");
        }

        private void PreviewExport(string title, string data, string filter)
        {
            if (string.IsNullOrWhiteSpace(data))
            {
                MessageBox.Show(this, "There is no exportable URI data yet.", "NEXORA", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var preview = new Window
            {
                Owner = this, Title = title + " preview", Width = 720, Height = 520,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = new SolidColorBrush(Color.FromRgb(22, 28, 31))
            };
            var panel = new DockPanel { Margin = new Thickness(14) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var close = new Button { Content = "Close", MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
            close.Click += (s, e) => preview.Close();
            var save = new Button { Content = "Save file...", MinWidth = 95 };
            save.Click += (s, e) =>
            {
                var saveDialog = new SaveFileDialog
                {
                    Filter = filter,
                    FileName = title.Contains("JSON") ? "nexora-subscriptions.json" : "nexora-subscriptions.txt"
                };
                if (saveDialog.ShowDialog(preview) == true)
                    File.WriteAllText(saveDialog.FileName, data, System.Text.Encoding.UTF8);
            };
            actions.Children.Add(close);
            actions.Children.Add(save);
            DockPanel.SetDock(actions, Dock.Bottom);
            panel.Children.Add(actions);
            panel.Children.Add(new TextBox
            {
                Text = data, IsReadOnly = true, AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas")
            });
            preview.Content = panel;
            preview.ShowDialog();
        }


        private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/Br0k3n-069/Nexora/releases/latest");
                request.UserAgent = "NEXORA-Update-Checker";
                request.Timeout = 10000;
                string json;
                using (var response = (HttpWebResponse)await request.GetResponseAsync())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    json = await reader.ReadToEndAsync();

                var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                var url = Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]+)\"");
                if (!tag.Success)
                {
                    MessageBox.Show(this, "GitHub did not return a release version.", "NEXORA updates", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                MessageBox.Show(this, "Latest published release: " + tag.Groups[1].Value +
                    (url.Success ? Environment.NewLine + url.Groups[1].Value : "") +
                    Environment.NewLine + "Current local build: 0.2.0. This checker does not download or install updates automatically.",
                    "NEXORA updates", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (WebException ex)
            {
                var status = ex.Response as HttpWebResponse;
                if (status != null && status.StatusCode == HttpStatusCode.NotFound)
                    MessageBox.Show(this, "No GitHub Release has been published for this repository yet.", "NEXORA updates", MessageBoxButton.OK, MessageBoxImage.Information);
                else
                    MessageBox.Show(this, "Update check failed: " + ex.Message, "NEXORA updates", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "NEXORA updates", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ShowDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            var appFolder = AppDomain.CurrentDomain.BaseDirectory;
            var dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXORA");
            var engineFolder = Path.Combine(appFolder, "engines");
            var candidates = new[]
            {
                Path.Combine(engineFolder, "sing-box.exe"),
                Path.Combine(engineFolder, "xray.exe"),
                Path.Combine(engineFolder, "openvpn.exe"),
                Path.Combine(engineFolder, "wireguard.exe"),
                Path.Combine(engineFolder, "awg.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenVPN", "bin", "openvpn.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WireGuard", "wireguard.exe")
            };

            var report = new StringBuilder();
            report.AppendLine("NEXORA diagnostics");
            report.AppendLine("Application version: 0.2.0");
            report.AppendLine("Operating system: " + Environment.OSVersion.VersionString);
            report.AppendLine("Process architecture: " + (Environment.Is64BitProcess ? "64-bit" : "32-bit"));
            report.AppendLine("OS architecture: " + (Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit"));
            report.AppendLine("CLR: " + Environment.Version);
            report.AppendLine("Application folder: " + appFolder);
            report.AppendLine("Local data folder: " + dataFolder);
            report.AppendLine();
            report.AppendLine("External engine discovery (presence only; no executable is launched):");

            var found = 0;
            foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var exists = File.Exists(candidate);
                if (exists) found++;
                report.AppendLine((exists ? "[FOUND] " : "[MISSING] ") + candidate);
            }

            report.AppendLine();
            report.AppendLine("Detected engine binaries: " + found);
            report.AppendLine("Tunnel status: NOT CONFIGURED");
            report.AppendLine("This build does not start a VPN tunnel. A detected executable is not proof of a working or compatible backend.");
            report.AppendLine("Do not share this report publicly without reviewing local paths.");

            var window = new Window
            {
                Owner = this, Title = "NEXORA diagnostics", Width = 760, Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = new SolidColorBrush(Color.FromRgb(22, 28, 31)),
                Foreground = Brushes.White
            };
            var panel = new DockPanel { Margin = new Thickness(16) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var close = new Button { Content = "Close", MinWidth = 85, Margin = new Thickness(0, 0, 8, 0) };
            close.Click += (s, args) => window.Close();
            var copy = new Button { Content = "Copy report", MinWidth = 100 };
            copy.Click += (s, args) =>
            {
                Clipboard.SetText(report.ToString());
                MessageBox.Show(window, "Diagnostics copied to clipboard.", "NEXORA", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            actions.Children.Add(close);
            actions.Children.Add(copy);
            DockPanel.SetDock(actions, Dock.Bottom);
            panel.Children.Add(actions);
            panel.Children.Add(new TextBox
            {
                Text = report.ToString(), IsReadOnly = true, AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = Brushes.Transparent, Foreground = Brushes.White,
                BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas")
            });
            window.Content = panel;
            window.ShowDialog();
        }

        private void ShowChangelog_Click(object sender, RoutedEventArgs e)
        {
            ShowInfoWindow("NEXORA changelog", "NEXORA 0.2.0\n- Added local subscription manager and update-all action\n- Added URL subscription import and manual refresh\n- Added validated config-file import for OpenVPN and WireGuard / AmneziaWG\n- Added link and JSON export with preview\n- Added page fade transitions and reduced-motion setting\n- Added notifications, diagnostics and GitHub release checker\n- Added complete Release artifact packaging\n\nImportant: VPN tunnel backends are not included in this build.");
        }

        private void ShowAbout_Click(object sender, RoutedEventArgs e)
        {
            ShowInfoWindow("About NEXORA", "NEXORA 0.2.0\nWindows desktop network client\nWPF / .NET Framework 4.8\n\nLocal-first configuration and subscription manager.\n\nThe current build imports and stores configuration data but does not establish VPN tunnels. A compatible backend must be integrated and tested separately.");
        }

        private void ShowInfoWindow(string title, string content)
        {
            var window = new Window
            {
                Owner = this, Title = title, Width = 540, Height = 360,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = new SolidColorBrush(Color.FromRgb(22, 28, 31)),
                Foreground = Brushes.White
            };
            var panel = new DockPanel { Margin = new Thickness(20) };
            var close = new Button { Content = "Close", MinWidth = 85, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            close.Click += (s, e) => window.Close();
            DockPanel.SetDock(close, Dock.Bottom);
            panel.Children.Add(close);
            panel.Children.Add(new TextBox
            {
                Text = content, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI")
            });
            window.Content = panel;
            window.ShowDialog();
        }

        private static string GetSourceName(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) ? uri.Host : "Subscription";
        }
    }
}
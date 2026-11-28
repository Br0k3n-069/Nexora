using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using NEXORA.Models;

namespace NEXORA.Services
{
    public sealed class NotificationStore
    {
        private readonly string _path;
        public ObservableCollection<NotificationItem> Items { get; private set; }

        public int UnreadCount { get { return Items.Count(x => !x.IsRead); } }

        public NotificationStore()
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXORA");
            Directory.CreateDirectory(folder);
            _path = Path.Combine(folder, "notifications.json");
            Items = new ObservableCollection<NotificationItem>();
            Load();
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(_path)) return;
                using (var stream = File.OpenRead(_path))
                {
                    var serializer = new DataContractJsonSerializer(typeof(NotificationItem[]));
                    var rows = (NotificationItem[])serializer.ReadObject(stream);
                    Items.Clear();
                    foreach (var item in rows ?? new NotificationItem[0]) Items.Add(item);
                }
            }
            catch
            {
                Items.Clear();
            }
        }

        public void Add(string title, string message)
        {
            Items.Insert(0, new NotificationItem { Title = title, Message = message });
            while (Items.Count > 100) Items.RemoveAt(Items.Count - 1);
            Save();
        }

        public void MarkAllRead()
        {
            foreach (var item in Items) item.IsRead = true;
            Save();
        }

        public void Clear()
        {
            Items.Clear();
            Save();
        }

        private void Save()
        {
            var serializer = new DataContractJsonSerializer(typeof(NotificationItem[]));
            var temp = _path + ".tmp";
            using (var stream = File.Create(temp)) serializer.WriteObject(stream, Items.ToArray());
            if (File.Exists(_path))
            {
                var backup = _path + ".bak";
                if (File.Exists(backup)) File.Delete(backup);
                File.Replace(temp, _path, backup);
                if (File.Exists(backup)) File.Delete(backup);
            }
            else File.Move(temp, _path);
        }
    }
}
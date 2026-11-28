using System;
using System.Runtime.Serialization;

namespace NEXORA.Models
{
    [DataContract]
    public sealed class NotificationItem
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Title { get; set; }
        [DataMember] public string Message { get; set; }
        [DataMember] public DateTime CreatedAt { get; set; }
        [DataMember] public bool IsRead { get; set; }

        public NotificationItem()
        {
            Id = Guid.NewGuid().ToString("N");
            CreatedAt = DateTime.UtcNow;
        }

        public string DisplayText
        {
            get { return CreatedAt.ToLocalTime().ToString("g") + "  ·  " + Title + Environment.NewLine + Message; }
        }
    }
}
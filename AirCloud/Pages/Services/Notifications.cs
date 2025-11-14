using System.Collections.Concurrent;

namespace AirCloud.Pages.Services
{
    public record Notification(int Id, string Title, string Message, string Type, DateTime CreatedAt, bool IsRead);
    public record UserActivity(int Id, string Username, string Action, DateTime Timestamp, string? IpAddress);

    public interface INotificationService
    {
        void Add(string title, string message, string type = "Info");
        IReadOnlyList<Notification> GetRecent(int take = 10);
        int UnreadCount();
        void MarkAllRead();
    }

    public interface IActivityService
    {
        void Log(string username, string action, string? ipAddress = null);
        IReadOnlyList<UserActivity> GetRecent(int take = 20);
    }

    public class InMemoryNotificationService : INotificationService
    {
        private int _id = 0;
        private readonly ConcurrentQueue<Notification> _items = new();

        public void Add(string title, string message, string type = "Info")
        {
            var n = new Notification(Interlocked.Increment(ref _id), title, message, type, DateTime.UtcNow, false);
            _items.Enqueue(n);
            while (_items.Count > 200)
            {
                _items.TryDequeue(out _);
            }
        }

        public IReadOnlyList<Notification> GetRecent(int take = 10)
        {
            return _items.Reverse().Take(take).ToList();
        }

        public int UnreadCount()
        {
            return _items.Count(x => !x.IsRead);
        }

        public void MarkAllRead()
        {
            var list = _items.ToArray();
            _items.Clear();
            foreach (var n in list)
            {
                _items.Enqueue(n with { IsRead = true });
            }
        }
    }

    public class InMemoryActivityService : IActivityService
    {
        private int _id = 0;
        private readonly ConcurrentQueue<UserActivity> _items = new();

        public void Log(string username, string action, string? ipAddress = null)
        {
            var a = new UserActivity(Interlocked.Increment(ref _id), username, action, DateTime.UtcNow, ipAddress);
            _items.Enqueue(a);
            while (_items.Count > 500)
            {
                _items.TryDequeue(out _);
            }
        }

        public IReadOnlyList<UserActivity> GetRecent(int take = 20)
        {
            return _items.Reverse().Take(take).ToList();
        }
    }
}

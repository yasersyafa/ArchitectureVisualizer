namespace AvPatterns
{
    public sealed class Updated { }

    public static class Bus
    {
        public static void Publish<T>(T value) { }
        public static void Publish(System.Type type) { }
        public static void Subscribe<T>(System.Action<T> handler) { }
    }

    public static class OtherBus
    {
        public static void Publish<T>(T value) { }
        public static void Subscribe<T>(System.Action<T> handler) { }
    }

    public sealed class Publisher
    {
        public void Send()
        {
            Bus.Publish(new Updated());
            Bus.Publish(typeof(Updated));
            OtherBus.Publish(new Updated());
        }

        public void SendDynamic(System.Type type) => Bus.Publish(type);
        public void SendGeneric<T>(T value) => Bus.Publish(value);
    }

    public sealed class Subscriber
    {
        public void Listen()
        {
            Bus.Subscribe<Updated>(OnUpdate);
            OtherBus.Subscribe<Updated>(OnUpdate);
        }

        public void ListenGeneric<T>(System.Action<T> handler) => Bus.Subscribe(handler);
        private void OnUpdate(Updated value) { }
    }
}

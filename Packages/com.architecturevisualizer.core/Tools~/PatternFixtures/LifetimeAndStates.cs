namespace AvPatterns
{
    public sealed class SharedStore
    {
        private SharedStore() { }
        public static SharedStore Instance { get; } = new SharedStore();
        public static SharedStore Get() => Instance;
        public static SharedStore Create() => new SharedStore();
        public static SharedStore Fresh { get { return new SharedStore(); } }
    }

    public sealed class OrdinaryStore
    {
        public OrdinaryStore() { }
        public static OrdinaryStore Instance { get; } = new OrdinaryStore();
    }

    public sealed class StoreClient
    {
        public void UseStores()
        {
            var first = SharedStore.Instance;
            var second = SharedStore.Get();
            var factory = SharedStore.Create();
            var freshProperty = SharedStore.Fresh;
            var other = OrdinaryStore.Instance;
        }
    }

    public interface IMode { }
    public class IdleMode : IMode { }
    public sealed class ActiveMode : IMode { }

    public static class Machine
    {
        public static void Set(IMode mode) { }
        public static void Set<T>() where T : IMode { }
    }

    public static class OtherMachine
    {
        public static void Set(IMode mode) { }
    }

    public sealed class Driver
    {
        public void Drive(ActiveMode known, IMode selected, IdleMode open)
        {
            Machine.Set(new IdleMode());
            Machine.Set(known);
            Machine.Set<ActiveMode>();
            Machine.Set(selected);
            Machine.Set(open);
            Machine.Set(null);
            OtherMachine.Set(new IdleMode());
        }

        public void DriveGeneric<T>() where T : IMode => Machine.Set<T>();
    }
}

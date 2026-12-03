namespace AvPatterns
{
    public interface IService { }
    public sealed class Service : IService { }

    public static class Locator
    {
        public static T Get<T>() => default;
        public static void Register<TContract, TImplementation>() where TImplementation : TContract { }
    }

    public static class Lookalike
    {
        public static T Get<T>() => default;
        public static void Register<TContract, TImplementation>() where TImplementation : TContract { }
    }

    public sealed class Consumer
    {
        public void Read()
        {
            Locator.Get<IService>();
            Lookalike.Get<Service>();
        }

        public void ReadGeneric<T>() => Locator.Get<T>();
    }

    public sealed class Composition
    {
        public void Register()
        {
            Locator.Register<IService, Service>();
            Lookalike.Register<IService, Service>();
        }

        public void RegisterGeneric<T>() where T : IService => Locator.Register<IService, T>();
    }
}

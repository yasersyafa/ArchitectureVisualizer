using System;

namespace AvDiagnostics.Lookalikes
{
    [AttributeUsage(AttributeTargets.Field)]
    public class SerializeField : Attribute { }

    [AttributeUsage(AttributeTargets.Class)]
    public class RequireComponent : Attribute
    {
        public RequireComponent(Type type) { }
    }

    public class MonoBehaviour { }
    public class ScriptableObject { public static T CreateInstance<T>() => default; }
    public class Component { public T GetComponent<T>() => default; }
    public class Object { public static T FindAnyObjectByType<T>() => default; }
    public class UnityEvent
    {
        public void AddListener(Action callback) { }
        public void Invoke() { }
    }

    [RequireComponent(typeof(Component))]
    public class LookalikeConsumer : MonoBehaviour
    {
        [SerializeField] public Component Serialized;
        public UnityEvent Alarm;

        public void Call()
        {
            Serialized.GetComponent<Component>();
            Object.FindAnyObjectByType<Component>();
            ScriptableObject.CreateInstance<Component>();
            Alarm.AddListener(Call);
            Alarm.Invoke();
        }
    }

    public class HidingConsumer : UnityEngine.MonoBehaviour
    {
        public new T GetComponent<T>() => default;
        public void Call() => GetComponent<AvDiagnostics.Native.Receiver>();
    }
}

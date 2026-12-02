using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace AvDiagnostics.Native
{
    public class FixtureBehaviour : MonoBehaviour { }
    public class Receiver : MonoBehaviour { public void Handle() { } }
    public class SettingsAsset : ScriptableObject { }

    [RequireComponent(typeof(Receiver), typeof(Transform))]
    public class ClassifiedConsumer : FixtureBehaviour
    {
        [SerializeField] private Receiver _target = null;
        [SerializeField] private List<Receiver> _targets = new();
        [field: SerializeField] public Receiver Stored { get; private set; }
        public UnityEvent Alarm;

        public void Bind()
        {
            GetComponent<Receiver>();
            gameObject.GetComponentInParent(typeof(Receiver));
            TryGetComponent<Receiver>(out _);
            GetComponentsInChildren<Receiver>(true);
            UnityEngine.Object.FindAnyObjectByType<Receiver>();
            Resources.FindObjectsOfTypeAll(typeof(Receiver));
            ScriptableObject.CreateInstance<SettingsAsset>();
            Alarm.AddListener(_target.Handle);
            Alarm.RemoveListener(_target.Handle);
            Alarm.Invoke();
        }

        public void DynamicTargets(string name, Type type)
        {
            GetComponent(name);
            gameObject.GetComponent(type);
            Alarm.AddListener(() => _target.Handle());
        }
    }
}

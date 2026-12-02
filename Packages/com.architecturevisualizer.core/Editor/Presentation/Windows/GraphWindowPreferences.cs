using UnityEditor;
using UnityEngine;

namespace ArchitectureVisualizer.Editor.Windows
{
    [FilePath("UserSettings/ArchitectureVisualizerWindow.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class GraphWindowPreferences : ScriptableSingleton<GraphWindowPreferences>
    {
        [SerializeField] private bool _topToBottom;
        [SerializeField] private int _groupDepth = 1;

        public bool TopToBottom => _topToBottom;
        public int GroupDepth => Mathf.Clamp(_groupDepth, 0, 32);

        public void Keep(bool topToBottom, int groupDepth)
        {
            if (_topToBottom == topToBottom && _groupDepth == groupDepth)
                return;
            _topToBottom = topToBottom;
            _groupDepth = groupDepth;
            Save(true);
        }
    }
}

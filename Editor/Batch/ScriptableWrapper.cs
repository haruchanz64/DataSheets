using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScriptableDataToolkit.Editor.Batch
{
    /// <summary>
    /// Pairs a <see cref="ScriptableObject"/> instance with its <see cref="UnityEditor.SerializedObject"/> handle and editor UI metadata.
    /// Implements <see cref="IDisposable"/> to release the serialized handle and optionally destroy unpersisted draft instances.
    /// </summary>
    public class ScriptableWrapper : IDisposable
    {
        /// <summary>
        /// Underlying in-memory draft or persisted <see cref="ScriptableObject"/> instance.
        /// </summary>
        public ScriptableObject Instance { get; private set; }

        /// <summary>
        /// Serialized inspection handle bound to <see cref="Instance"/>; null after disposal.
        /// </summary>
        public SerializedObject SerializedObject { get; private set; }

        /// <summary>
        /// Desired asset filename without the <c>.asset</c> extension.
        /// </summary>
        public string AssetName;

        /// <summary>
        /// Project-relative asset path for loaded assets, or null for unpersisted drafts.
        /// </summary>
        public string SourceAssetPath { get; internal set; }

        /// <summary>
        /// Returns <c>true</c> when this wrapper represents an existing asset loaded from disk.
        /// </summary>
        public bool IsExistingAsset => !string.IsNullOrEmpty(SourceAssetPath);

        /// <summary>
        /// Controls whether this entry's property foldout is expanded in the Editor window.
        /// </summary>
        public bool IsExpanded { get; set; } = true;

        private bool _disposed;

        /// <summary>
        /// Creates a wrapper and allocates a <see cref="UnityEditor.SerializedObject"/> for <paramref name="instance"/>.
        /// </summary>
        /// <param name="instance">Non-null <see cref="ScriptableObject"/> to wrap.</param>
        /// <param name="defaultName">Initial asset filename without extension.</param>
        /// <param name="sourceAssetPath">Project-relative path if <paramref name="instance"/> already exists on disk; otherwise null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public ScriptableWrapper(ScriptableObject instance, string defaultName, string sourceAssetPath = null)
        {
            if (instance == null)
            {
                throw new ArgumentNullException(nameof(instance));
            }

            Instance = instance;
            SerializedObject = new SerializedObject(instance);
            AssetName = defaultName;
            SourceAssetPath = sourceAssetPath;
        }

        /// <summary>
        /// Disposes the <see cref="SerializedObject"/> handle and destroys <see cref="Instance"/> if it is not persisted on disk.
        /// </summary>
        public void Dispose()
        {
            Dispose(destroyUnpersistedInstance: true);
        }

        /// <summary>
        /// Releases the <see cref="SerializedObject"/> handle and optionally destroys an unpersisted <see cref="Instance"/>.
        /// Subsequent calls are no-ops.
        /// </summary>
        /// <param name="destroyUnpersistedInstance">
        /// When <c>true</c>, destroys <see cref="Instance"/> via <see cref="Object.DestroyImmediate(Object)"/> if it is not persisted on disk;
        /// pass <c>false</c> after exporting so newly created assets remain intact.
        /// </param>
        public void Dispose(bool destroyUnpersistedInstance)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            SerializedObject?.Dispose();
            SerializedObject = null;

            if (destroyUnpersistedInstance && Instance != null && !EditorUtility.IsPersistent(Instance))
            {
                Object.DestroyImmediate(Instance);
            }

            Instance = null;
        }
    }
}

using UnityEngine;
using UnityEngine.AI;

namespace Game.World
{
    /// <summary>
    /// Loads the map's baked NavMesh. The data is built in the editor by the map builder with Unity's runtime
    /// NavMeshBuilder, so the project does not need the AI Navigation package.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class MapNavMesh : MonoBehaviour
    {
        [SerializeField] NavMeshData data;

        NavMeshDataInstance _instance;

        public NavMeshData Data => data;

        public void SetData(NavMeshData navMeshData) => data = navMeshData;

        void OnEnable()
        {
            if (data == null)
            {
                Debug.LogError("MapNavMesh has no NavMesh data. Rebuild the map (Game > Setup > 3. Build Test Map).", this);
                return;
            }
            _instance = NavMesh.AddNavMeshData(data, transform.position, transform.rotation);
        }

        void OnDisable()
        {
            if (_instance.valid) _instance.Remove();
        }
    }
}

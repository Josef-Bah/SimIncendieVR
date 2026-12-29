using UnityEngine;
using UnityEngine.AI;

public class EvacueeSpawner : MonoBehaviour
{
    [Tooltip("Characters to spawn (cycled). Each one needs a NavMeshAgent + Evacuee on its root.")]
    public GameObject[] evacueePrefabs;
    [Tooltip("Every Nth person can not swim")]
    public int frightenedEvery = 3;

    public int SpawnAll()
    {
        Transform parent = GameObject.Find("SpawnPoints").transform;   // search by name
        int count = 0;
        foreach (Transform p in parent)
        {
            // make sure the person stands on the NavMesh
            Vector3 pos = p.position;
            if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 3f, NavMesh.AllAreas)) pos = hit.position;

            // cycle the characters, shifted every 3 people so "the one who can not swim" is not always the same model
            GameObject prefab = evacueePrefabs[(count + count / 3) % evacueePrefabs.Length];
            GameObject go = Instantiate(prefab, pos, p.rotation);          // instantiation
            Evacuee ev = go.GetComponent<Evacuee>();
            ev.frightened = frightenedEvery > 0 && count % frightenedEvery == 1;
            go.name = $"Evacuee_{count + 1}" + (ev.frightened ? " (can't swim)" : "");
            count++;
        }
        return count;
    }
}

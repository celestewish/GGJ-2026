using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class TricksterSpecial : CharacterParentClass
{
    [Header("Clone Prefabs")]
    [SerializeField] private GameObject purpleClonePrefab;
    [SerializeField] private GameObject greenClonePrefab;
    [SerializeField] private GameObject goldClonePrefab;
    [SerializeField] private float decoyLifetime = 8f;

    // Offset so it doesn’t spawn exactly on top of the player
    [SerializeField] private Vector2 spawnOffset = new Vector2(0.5f, 0f);

    [Header("Audio")]
    public AudioClip tricksterSound;
    public AudioClip punch;
    public AudioClip succPunch;

    [Header("Poof Effect")]
    public GameObject poofPrefab;
    [SerializeField] GameObject ConfettiPrefab;

    protected override void Awake()
    {
        base.Awake();
        attackClip = tricksterSound;
        swingPunch = punch;
        successPunch = succPunch;
    }

    protected override void PerformSpecial()
    {
        base.PerformSpecial();
        // Finds prefab and spawns it if possible
        GameObject prefabToSpawn = GetRandomClonePrefab();
        if (prefabToSpawn == null)
        {
            Debug.LogWarning("No clone prefab assigned on " + name);
            return;
        }

        Vector3 spawnPos = transform.position + (Vector3)spawnOffset;
        Quaternion spawnRot = Quaternion.identity;

        if (poofPrefab != null)
        {
            Instantiate(poofPrefab, transform.position + Vector3.up * 0.2f, Quaternion.identity);
        }
        SpawnDecoy(prefabToSpawn, spawnPos, spawnRot);
    }

    // The clones reuse the playable prefabs, so they must not join the match as players
    private void SpawnDecoy(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        GameObject holder = new GameObject("DecoyHolder");
        holder.SetActive(false);

        GameObject decoy = Instantiate(prefab, position, rotation, holder.transform);
        decoy.GetComponent<CharacterParentClass>().IsDecoy = true;
        decoy.GetComponent<PlayerInput>().enabled = false;
        decoy.transform.SetParent(null, true);

        Destroy(holder);
        Destroy(decoy, decoyLifetime);
    }

    private GameObject GetRandomClonePrefab()
    {
        List<GameObject> options = new List<GameObject>();
        if (purpleClonePrefab != null) options.Add(purpleClonePrefab);
        if (greenClonePrefab != null) options.Add(greenClonePrefab);
        if (goldClonePrefab != null) options.Add(goldClonePrefab);

        return options.Count > 0 ? options[Random.Range(0, options.Count)] : null;
    }

    protected override void Death()
    {
        Instantiate(ConfettiPrefab, transform.position, Quaternion.identity);
        base.Death();
       
    }
}

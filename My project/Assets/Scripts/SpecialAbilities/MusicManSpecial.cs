using System.Collections.Generic;
using UnityEngine;

public class MusicManSpecial : CharacterParentClass
{
    [Header("Special Settings")]
    public float specialRadius = 3f;
    public float knockbackForce = 5f;
    public LayerMask enemyLayer;

    [Header("Audio")]
    public AudioClip specialSfx;
    [Range(0f, 1f)] public float sfxVolume = 1f;
    public AudioClip punch;
    public AudioClip succPunch;

    [Header("Shockwave Prefab")]
    public GameObject shockwavePrefab;

    [Header("VFX")]
    public GameObject saxPrefab;
    [SerializeField] GameObject ConfettiPrefab;

    protected override void Awake()
    {
        base.Awake();
        swingPunch = punch;
        successPunch = succPunch;
    }


    // Inherited method
    protected override void PerformSpecial()
    {
        // Find all enemies in radius
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, specialRadius, enemyLayer);

        // Apply knockback to each enemy
        HashSet<CharacterParentClass> alreadyHit = new HashSet<CharacterParentClass>();
        foreach (Collider2D hit in hits)
        {
            Rigidbody2D enemyRb = hit.attachedRigidbody;
            if (enemyRb == null) continue;

            // Players have several colliders, so only push each one once
            CharacterParentClass enemy = enemyRb.GetComponent<CharacterParentClass>();
            if (enemy == null || enemy == this || !alreadyHit.Add(enemy)) continue;

            Vector2 direction = (enemyRb.position - (Vector2)transform.position).normalized;
            enemy.TakeKnockback(direction, knockbackForce);
        }
    }
    protected override void PlaySpecialEffects()
    {
        // Play loud sound
        if (audioSource != null && specialSfx != null)
        {
            audioSource.PlayOneShot(specialSfx, sfxVolume);
        }

        if (saxPrefab != null)
        {
            Instantiate(saxPrefab, transform.position, Quaternion.identity);
        }

        if (shockwavePrefab != null)
        {
            Instantiate(shockwavePrefab, transform.position, Quaternion.identity);
        }
    }

    protected override void PlayFallEffects()
    {
        Instantiate(ConfettiPrefab, transform.position, Quaternion.identity);
    }
}

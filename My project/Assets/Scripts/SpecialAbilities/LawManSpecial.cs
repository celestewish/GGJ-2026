using System.Collections;
using UnityEngine;

public class LawManSpecial : CharacterParentClass
{
    [Header("Baton Settings")]
    [SerializeField] private float batonHitStrength = 15;
    [SerializeField] private GameObject batonObject;
    [SerializeField] private float batonSwingAngle = 90f;
    [SerializeField] private float batonSwingTime = 0.25f;
    [SerializeField] private float batonCooldown = 1.5f;

    private float lastBatonTime = -999f;
    private bool isSwinging = false;
    private Quaternion batonRest;

    protected override bool IsSwinging => isAttacking || isSwinging;

    [Header("Audio")]
    public AudioClip lawManSound;
    public AudioClip lawManHitSound;
    public AudioClip punch;
    public AudioClip succPunch;

    [SerializeField] GameObject ConfettiPrefab;

    protected override void Awake()
    {
        base.Awake();
        batonRest = batonObject.transform.localRotation;
        swingPunch = punch;
        successPunch = succPunch;
    }

    // Instead of normal attack, LawMan swings his baton
    protected override void PerformSpecial()
    {
        if (isSwinging) return;
        if (Time.time < lastBatonTime + batonCooldown) return;

        lastBatonTime = Time.time;
        StartCoroutine(BatonSwingCoroutine());
    }

    public float GetBatonHitStrength()
    {
        // Only the special hits harder; the regular swing matches everyone else's punch
        return isSwinging ? batonHitStrength : hitStrength;
    }

    private IEnumerator BatonSwingCoroutine()
    {
        if (batonObject == null)
        {
            Debug.LogWarning("Baton object not assigned on " + name);
            yield break;
        }

        isSwinging = true;
        batonObject.SetActive(true);
        hitBox.gameObject.SetActive(true);

        // The baton's parent already faces where the player is looking
        Quaternion startRot = batonRest * Quaternion.Euler(0f, 0f, -batonSwingAngle * 0.5f);
        Quaternion endRot = batonRest * Quaternion.Euler(0f, 0f, batonSwingAngle * 0.5f);

        batonObject.transform.localRotation = startRot;

        float t = 0f;
        while (t < 1f && !isRespawning)
        {
            t += Time.deltaTime / batonSwingTime;
            batonObject.transform.localRotation = Quaternion.Slerp(startRot, endRot, t);
            yield return null;
        }

        batonObject.SetActive(false);
        batonObject.transform.localRotation = batonRest;
        hitBox.gameObject.SetActive(false);
        isSwinging = false;
    }
    protected override void PlaySpecialEffects()
    {
        if (audioSource != null && lawManSound != null)
        {
            audioSource.PlayOneShot(lawManSound);
        }
    }

    public void OnBatonHit()
    {
        PlayEffect(CharacterEffect.Hit);
    }

    protected override void PlayHitEffects()
    {
        if (isActiveAndEnabled && audioSource != null && lawManHitSound != null)
        {
            StartCoroutine(PlayHitDelayed(lawManHitSound, 0.2f));
        }
    }
    private IEnumerator PlayHitDelayed(AudioClip clip, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (audioSource != null)
        {
            Debug.Log("Clip played");
            audioSource.PlayOneShot(clip);
        }
    }

    protected override void PlayFallEffects()
    {
        Instantiate(ConfettiPrefab, transform.position, Quaternion.identity);
    }

}

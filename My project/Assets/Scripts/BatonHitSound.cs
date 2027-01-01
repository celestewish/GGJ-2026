using System.Collections.Generic;
using UnityEngine;

public class BatonHitSound : MonoBehaviour
{
    public LawManSpecial currentPlayer;

    // One hit per player per swing
    private readonly HashSet<CharacterParentClass> alreadyHit = new HashSet<CharacterParentClass>();

    void OnEnable()
    {
        alreadyHit.Clear();
    }

    void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.CompareTag("HurtBox") && collision.transform.parent.parent != null && collision.transform.parent.parent != currentPlayer.transform)
        {
            CharacterParentClass attackedPlayer = collision.transform.parent.parent.GetComponent<CharacterParentClass>();
            if (!alreadyHit.Add(attackedPlayer)) return;

            currentPlayer.OnBatonHit();

            Debug.Log("Attacked player");
            Vector2 direction = (collision.transform.parent.position - transform.parent.position).normalized;
            attackedPlayer.TakeKnockback(direction, currentPlayer.GetBatonHitStrength());
        }
    }
}
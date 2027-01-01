using System;
using System.Collections;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[RequireComponent(typeof(Rigidbody2D))]
public class CharacterParentClass : MonoBehaviour
{
    private PlayerData playerData;

    [SerializeField] protected Transform rotateTransform;

    [Header("Movement Settings")]
    [SerializeField] protected float Speed = 1f;
    [SerializeField] protected Animator a;
 //   [SerializeField] protected float acceleration = 50f;

    [Header("Physics Settings")]
    [SerializeField] protected float weight = 1f; // Higher = Heavier = less knockback 
    [SerializeField] protected float friction = 5f; // Higher =Heavier= stops faster

    [Header("Combat Settings")]
    [SerializeField] protected float hitStrength = 10f;
    [SerializeField] protected float attackCooldown = 1f;
    [SerializeField] protected float lastAttackTime = -999f;
    [SerializeField] protected GameObject hitBox; // Child GameObject with Collider(Trigger)
    [SerializeField] private GameObject hurtbox; // Child GameObject with Collider(Trigger)
    [SerializeField] protected float specialCooldown = 5f;
    protected float specialRechargeRate;
    protected float currentSpecial = 1f;
    protected float maxSpecial = 100f;

    [Header("Audio")]
    [SerializeField] protected AudioSource audioSource;
    [SerializeField] protected AudioClip attackClip;
    [SerializeField] protected AudioClip swingPunch;
    [SerializeField] protected AudioClip successPunch;

    public string playerName;
    public string controllerID;

    [SerializeField] protected PlayerUI playerUI; //this needs a slider ui

    protected GameManager gameManager;

    [SerializeField] protected CrowdManager CrowdUI;

    protected Rigidbody2D rb;
    protected Vector2 moveInput;
    protected Vector2 lookInput;
    protected Vector3 lookDir;
    protected bool isAttacking = false;
    protected bool specialReady = false;
    protected bool doingSpecial = false;

    [Header("Respawn")]
    [SerializeField] protected float respawnDelay = 1.5f;
    [SerializeField] protected float respawnProtection = 1.5f;

    protected int lives = 1;
    protected bool isRespawning = false;
    private float protectedUntil = -999f;
    private Vector2 spawnPoint;
    private Collider2D body;

    // Decoys are the Trickster's clones: no player, no UI, no lives
    public bool IsDecoy { get; set; }

    // Puppets are drawn on a joining player's screen. The host decides what happens to them.
    public bool IsPuppet { get; set; }

    private bool isVisible = true;

    // A punch and a special can share a hitbox, so only one runs at a time
    protected virtual bool IsSwinging => isAttacking;

    protected virtual void Awake()
    {
        gameManager = GameManager.Instance != null ? GameManager.Instance : FindFirstObjectByType<GameManager>();

        PlayerUIManager barManager = FindFirstObjectByType<PlayerUIManager>();
        if (barManager != null && !IsDecoy)
        {
            playerUI = barManager.GetCurrentPlayerUI();
            if(playerUI != null)
            {
                if (playerData.characterData != null)
                {
                    playerUI.InitSpecialBar(playerData.playerIndex, playerData.characterData);
                    playerUI.gameObject.SetActive(true);
                }
            } else
            {
                Debug.LogError("Special Bar not set to a reference. Ensure there are enough special bars for each player.");
            }
        }

        rb = GetComponent<Rigidbody2D>();
        body = GetComponent<Collider2D>();
        a = GetComponent<Animator>();
        // Set drag to simulate friction
        rb.linearDamping = friction;
        rb.gravityScale = 0; // Assuming top-down; set to 1 for platformer
        rb.simulated = !IsPuppet;
        hitBox.gameObject.SetActive(false);
        playerName = gameObject.name;

        currentSpecial = 1f;
        maxSpecial = 100f;
        specialRechargeRate = maxSpecial / specialCooldown;
        if (playerUI != null) playerUI.SetSpecialBar(currentSpecial / maxSpecial);

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

    }

    // Runs after PlayerSpawn has placed the character
    protected virtual void Start()
    {
        spawnPoint = transform.position;

        if (!IsDecoy && gameManager != null)
        {
            lives = gameManager.LivesPerPlayer;
            if (playerUI != null) playerUI.SetLives(lives);
        }
    }

    public void SetPlayerData(PlayerData playerData)
    {
        this.playerData = playerData;
    }

    protected virtual void Update()
    {
        if (IsDecoy || IsPuppet) return;

        GainSpecial(currentSpecial);
        playerUI.IsReady(currentSpecial, maxSpecial);
        //Death();
    }

    protected virtual void Death()
    {
        //death
        /*    if (rb.position.y < -3 || rb.position.y > 3) //these values can be changed for the real board
            {
                this.gameObject.SetActive(false);
            }
            if (rb.position.x < -3 || rb.position.x > 3) //these values can be changed for the real board
            {
                this.gameObject.SetActive(false);
            }*/
        /*if (Mathf.Abs(rb.position.y) > 3 || Mathf.Abs(rb.position.x) > 3)
        {
            this.gameObject.SetActive(false);
        }*/
        if (IsDecoy)
        {
            PlayEffect(CharacterEffect.Fall);
            Destroy(gameObject);
            return;
        }

        if (this.gameObject.activeSelf && !isRespawning)
        {
            PlayEffect(CharacterEffect.Fall);
            lives--;
            playerUI.SetLives(lives);

            if (lives > 0)
            {
                if (CrowdUI != null)
                {
                    CrowdUI.CrowdCheer();
                }

                ResetSpecial();
                StartCoroutine(Respawn());
                return;
            }

            this.gameObject.SetActive(false);
            playerUI.Knockout();

            if (CrowdUI != null)
            {
                CrowdUI.CrowdCheer();
            }

            gameManager.KnockoutPlayer(playerData);
        }
    }


    // Clears anything a special left running when its player is knocked off
    protected virtual void ResetSpecial() { }

    // The object stays active so PlayerInput keeps its controller
    private IEnumerator Respawn()
    {
        isRespawning = true;
        rb.linearVelocity = Vector2.zero;
        rb.simulated = false;
        hitBox.gameObject.SetActive(false);
        SpriteRenderer[] sprites = GetComponentsInChildren<SpriteRenderer>();
        SetVisible(sprites, false);

        yield return new WaitForSeconds(respawnDelay);

        Vector2 position = PlayerSpawn.Instance != null ? PlayerSpawn.Instance.GetRespawnPoint(this) : spawnPoint;
        transform.position = position;
        rb.position = position;
        rb.linearVelocity = Vector2.zero;
        rb.simulated = true;
        isRespawning = false;
        protectedUntil = Time.time + respawnProtection;

        // Blink while protected
        bool visible = true;
        while (Time.time < protectedUntil && !isRespawning)
        {
            SetVisible(sprites, visible);
            visible = !visible;
            yield return new WaitForSeconds(0.1f);
        }

        if (!isRespawning) SetVisible(sprites, true);
    }

    private void SetVisible(SpriteRenderer[] sprites, bool visible)
    {
        isVisible = visible;
        foreach (SpriteRenderer sprite in sprites)
        {
            if (sprite != null) sprite.enabled = visible;
        }
    }

    // Takes a player who left an online match out of it
    public void Eliminate()
    {
        if (!gameObject.activeSelf) return;

        StopAllCoroutines();
        isRespawning = false;
        lives = 1;
        Death();
    }

    // --- Online play ---

    // For characters that aren't driven by a controller plugged into this computer
    public static CharacterParentClass SpawnWithoutInput(GameObject prefab, Vector3 position, Action<CharacterParentClass> setup)
    {
        // Under an inactive parent nothing wakes up until setup is done
        GameObject holder = new GameObject("SpawnHolder");
        holder.SetActive(false);

        GameObject spawned = Instantiate(prefab, position, Quaternion.identity, holder.transform);
        spawned.GetComponent<PlayerInput>().enabled = false;
        CharacterParentClass character = spawned.GetComponent<CharacterParentClass>();
        setup(character);

        spawned.transform.SetParent(null, true);
        Destroy(holder);
        return character;
    }

    public CharacterState ReadState(byte id, byte mask)
    {
        CharacterState.Flags flags = 0;
        if (gameObject.activeSelf)
        {
            if (a.GetBool("IsMoving")) flags |= CharacterState.Flags.Moving;
            if (a.GetBool("IsLeft")) flags |= CharacterState.Flags.FacingLeft;
            if (a.GetBool("IsAttacking")) flags |= CharacterState.Flags.Attacking;
        }
        if (hitBox.activeSelf) flags |= CharacterState.Flags.HitboxOn;
        if (isVisible) flags |= CharacterState.Flags.Visible;
        if (!gameObject.activeSelf) flags |= CharacterState.Flags.Out;
        if (IsDecoy) flags |= CharacterState.Flags.Decoy;

        return new CharacterState
        {
            id = id,
            mask = mask,
            flags = flags,
            lives = (byte)Mathf.Max(lives, 0),
            position = transform.position,
            angle = rotateTransform.eulerAngles.z,
            hitboxAngle = hitBox.transform.localEulerAngles.z,
            special = currentSpecial / maxSpecial
        };
    }

    public void ShowState(CharacterState state)
    {
        if (!gameObject.activeSelf) return;

        if (playerUI != null)
        {
            playerUI.SetLives(state.lives);
            playerUI.SetSpecialBar(state.special);
            playerUI.IsReady(state.special, 1f);
        }

        if (state.Has(CharacterState.Flags.Out))
        {
            if (playerUI != null) playerUI.Knockout();
            gameObject.SetActive(false);
            return;
        }

        transform.position = state.position;
        rotateTransform.rotation = Quaternion.Euler(0f, 0f, state.angle);
        hitBox.transform.localRotation = Quaternion.Euler(0f, 0f, state.hitboxAngle);
        hitBox.SetActive(state.Has(CharacterState.Flags.HitboxOn));

        a.SetBool("IsMoving", state.Has(CharacterState.Flags.Moving));
        a.SetBool("IsLeft", state.Has(CharacterState.Flags.FacingLeft));
        a.SetBool("IsAttacking", state.Has(CharacterState.Flags.Attacking));

        bool visible = state.Has(CharacterState.Flags.Visible);
        if (visible != isVisible) SetVisible(GetComponentsInChildren<SpriteRenderer>(true), visible);
    }

    // Sounds and visuals only. The host also passes them on to everyone who joined.
    public void PlayEffect(CharacterEffect effect)
    {
        switch (effect)
        {
            case CharacterEffect.Swing: PlaySwingEffects(); break;
            case CharacterEffect.Special: PlaySpecialEffects(); break;
            case CharacterEffect.Hit: PlayHitEffects(); break;
            case CharacterEffect.Fall: PlayFallEffects(); break;
        }

        OnlineGame.ReportEffect(this, effect);
    }

    protected virtual void PlaySwingEffects()
    {
        if (audioSource != null && swingPunch != null)
        {
            audioSource.PlayOneShot(swingPunch);
        }
    }

    protected virtual void PlaySpecialEffects()
    {
        if (audioSource != null && attackClip != null)
        {
            audioSource.PlayOneShot(attackClip);
        }
    }

    protected virtual void PlayHitEffects() { }

    protected virtual void PlayFallEffects() { }

    // --- Input System Events ---

    public void OnMove(InputValue value)
    {
        SetMove(value.Get<Vector2>());
    }

    public void SetMove(Vector2 move)
    {
        moveInput = move;
        if (!moveInput.Equals(Vector2.zero))
        {
            a.SetBool("IsMoving", true);
        }
        else
        {
            a.SetBool("IsMoving", false);
        }

        if(moveInput.x < 0)
        {
            a.SetBool("IsLeft", true);
        }
        else if(moveInput.x > 0)
        {
            a.SetBool("IsLeft", false);
        }
    }

    public void OnLook(InputValue value)
    {
        lookInput = value.Get<Vector2>();

        lookDir = new Vector3(lookInput.x, lookInput.y, 0);

        //Apply different look code depending on controllerID
        if (playerData.controlScheme == "Keyboard&Mouse")
        {
            Vector3 mousePos = Camera.main.ScreenToWorldPoint(lookDir);
            lookDir = (new Vector3(mousePos.x, mousePos.y, 0) - new Vector3(transform.position.x, transform.position.y, 0)).normalized;
        }
        else
        {
            lookDir.Normalize();
        }

        /*if (lookInput != Vector2.zero)
        {
            Quaternion rot = Quaternion.FromToRotation(transform.up, lookDir);
            //float angle = Mathf.Atan2(lookInput.y, lookInput.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Slerp(transform.rotation, rot * transform.rotation, 1 / (weight + 1) * Time.deltaTime * 25);
        }*/
    }

    public void SetLook(Vector2 direction)
    {
        lookInput = direction;
        lookDir = direction;
    }

    public void OnAttack(InputValue value)
    {
        if (value.isPressed) TryAttack();
    }

    public void TryAttack()
    {
        if (!isRespawning && !IsSwinging && Time.time >= lastAttackTime + attackCooldown)
        {
            StartCoroutine(Attack());
        }
    }

    public void OnSpecial(InputValue value)
    {
        if (value.isPressed) TrySpecial();
    }

    public void TrySpecial()
    {
        if (!isRespawning && !IsSwinging && currentSpecial >= maxSpecial && !specialReady)
        {
            StartCoroutine(Special());
        }
    }



    protected void FixedUpdate()
    {
        if (IsPuppet) return;

        Move();
        Friction();
        
    }
    //New Input System
   //Movement (Keyboard and Controller)
 /*   protected virtual void HandleInput()
    {
       // inputVector = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));// this made me change the settings to allow BOTH old and new input systems.
    }*/

    protected virtual void Move()
    {
        //rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, moveInput * Speed, friction * Time.deltaTime * 10);

        rb.AddForce(moveInput * Speed * Time.deltaTime * 5, ForceMode2D.Impulse);

        //Apply gradual rotation based on weight factor
        if (lookDir != Vector3.zero)
        {
            Quaternion rot = Quaternion.FromToRotation(rotateTransform.up, lookDir);
            rotateTransform.rotation = Quaternion.Slerp(rotateTransform.rotation, rot * rotateTransform.rotation, 1 / weight * Time.deltaTime * 25);
        }
    }
  
    //Friction
    protected virtual void Friction()
    {
        //  can override this method for custom complex friction physics.
        rb.linearDamping = friction;
    }

    //Cooldown
    protected virtual IEnumerator Attack()
    {
        if (Time.time < lastAttackTime + attackCooldown) yield break;

        isAttacking = true;
        PerformAttack();
        lastAttackTime = Time.time;
        a.SetBool("IsAttacking", true);
        yield return new WaitForSeconds(0.2f); // Attack animation time
        isAttacking = false;
        a.SetBool("IsAttacking", false);
        hitBox.gameObject.SetActive(false);
    }
    //Attack
    protected virtual void PerformAttack()
    {
        Debug.Log(gameObject.name + " attacked with strength: " + hitStrength);
        // 1. Activate Hitbox Object via animation event or script
        hitBox.gameObject.SetActive(true);
        PlayEffect(CharacterEffect.Swing);
    }
    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.gameObject.CompareTag("Player"))
        {
            OnPunchHit();
        }
    }
    protected void OnPunchHit()
    {
        if (audioSource != null && successPunch != null)
        {
            StartCoroutine(PlayHitDelayed(successPunch, 0.2f));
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
    public float GetStrength()
    {
        return hitStrength;
    }

    //Weight
    public virtual void TakeKnockback(Vector2 direction, float force)
    {
       // Knockback
        if (isRespawning || Time.time < protectedUntil) return;

        // Reduce force based on weight
        float finalForce = force / weight;
        rb.AddForce(direction * finalForce, ForceMode2D.Impulse);
    }

    

    //special
    protected virtual void PerformSpecial()
    {
        //PUT character special code here.
    }
    // gain meter
    public void GainSpecial(float amount)
    {
        if (!doingSpecial)
        {
            currentSpecial = Mathf.Clamp(currentSpecial + (specialRechargeRate * Time.deltaTime), 0f, maxSpecial);
            playerUI.SetSpecialBar(currentSpecial / maxSpecial);
        }
    }
    protected virtual IEnumerator Special()
    {
        // Check if meter is full
        if (currentSpecial >= maxSpecial && !specialReady)
        {
            specialReady = true;
            PerformSpecial();
            PlayEffect(CharacterEffect.Special);
            // Consume the meter
            currentSpecial = 1f;
            playerUI.SetSpecialBar(currentSpecial / maxSpecial);
            playerUI.IsReady(currentSpecial, maxSpecial);
            yield return new WaitForSeconds(1f);
            specialReady = false;
            playerUI.IsReady(currentSpecial, maxSpecial);
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        // Child hitboxes report here too, so only count the body itself leaving the ring
        if(!IsPuppet && !isRespawning && collision.CompareTag("Boundary") && body.IsTouching(collision))
        {
            Death();
        }
    }

    public void changeStat(int id, int value, bool addative) //writes to player stats, when called with addative set to true, will add value instead of overwriting
    {
        switch (id) //not the nicest code block but should do the job
        {
            case 0:
                if (addative) Speed += value;
                else Speed = value;
                break;
            case 1:
                if (addative) weight += value;
                else weight = value;
                break;
            case 2:
                if (addative) friction += value;
                else friction = value;
                break;
            case 3:
                if (addative) hitStrength += value;
                else hitStrength = value;
                break;
            case 4:
                if (addative) attackCooldown += value;
                else attackCooldown = value;
                break;
        }
    }
  


}

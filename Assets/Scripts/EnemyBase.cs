using UnityEngine;
using System.Collections;

/// <summary>
/// 1.4.11 ADDS:
/// - Sabotage: enemies spawn with up to 50% of their HP already missing if PlayerStats.EnemyHealthMissingPercent > 0
/// </summary>
public abstract class EnemyBase : MonoBehaviour
{
    public static readonly System.Collections.Generic.List<EnemyBase> ActiveEnemies = new System.Collections.Generic.List<EnemyBase>();
    protected PlayerStats DamageOwner;
    float _nextRetarget;
    public CombatStatus Status { get; private set; }
    public bool IsMarked { get => Status != null && Status.Has(DebuffKind.Marked); set { if (value) Status?.Apply(DebuffKind.Marked, 1); else Status?.Remove(DebuffKind.Marked); } }
    public float HealthRemaining => CurrentHealth;
    float _fractionalDamage;
    protected float CombatTime { get; private set; }
    protected float AttackDeltaTime => Time.fixedDeltaTime * (Status != null ? Status.AttackMultiplier : 1);
    public float AttackDamageMultiplier => Status != null ? Status.DamageMultiplier : 1;
    float _launchUntil;
    bool _motionStopped;
    RigidbodyConstraints2D _movingConstraints;
    void OnEnable() { if (!ActiveEnemies.Contains(this)) ActiveEnemies.Add(this); }
    protected virtual void OnDisable() { ActiveEnemies.Remove(this); SetMotionStopped(false); }

    // Damage/death callbacks can disable enemies and mutate the registry synchronously.
    // Callers that deal area damage keep their own reusable snapshot, without per-tick allocations.
    public static void CopyActiveEnemies(System.Collections.Generic.List<EnemyBase> destination)
    {
        destination.Clear();
        destination.AddRange(ActiveEnemies);
    }

    public static EnemyBase Nearest(Vector2 position, EnemyBase exclude = null)
    {
        EnemyBase nearest = null;
        float distance = float.PositiveInfinity;
        foreach (var enemy in ActiveEnemies)
        {
            if (enemy == null || enemy == exclude || !enemy.IsAlive) continue;
            float d = ((Vector2)enemy.transform.position - position).sqrMagnitude;
            if (d < distance) { distance = d; nearest = enemy; }
        }
        return nearest;
    }

    public void TakeFractionalDamage(float damage, PlayerStats owner = null)
    {
        if (!CanTakeDamage) return;
        _fractionalDamage += Mathf.Max(0, damage);
        int whole = Mathf.FloorToInt(_fractionalDamage + .00001f);
        if (whole <= 0) return;
        _fractionalDamage -= whole;
        TakeDamage(whole, owner);
    }

    // Consumable world effects explicitly reach off-screen spawns; normal attacks keep protection.
    bool _itemDamage;
    public void TakeItemDamage(float damage, PlayerStats owner, bool instantDefeat = false)
    {
        bool previous = _itemDamage;
        _itemDamage = true;
        try { if (instantDefeat) Defeat(owner); else { DamageOwner = owner; ReceiveDamage(Mathf.Max(0, damage) * (IsMarked ? 2 : 1)); } }
        finally { _itemDamage = previous; }
    }

    public void ApplyItemStun(float seconds)
    {
        Status?.Apply(DebuffKind.Stunned, 5);
    }

    public void ApplyZoneSlow(float fraction, float seconds = .3f)
    {
        Status?.Apply(DebuffKind.Slowed, seconds);
    }

    public void TakeStatusDamage(float damage, PlayerStats owner)
    {
        if (!CanTakeDamage) return;
        DamageOwner = owner;
        ReceiveDamage(damage);
    }

    public void LaunchAndStun()
    {
        if (!CanTakeDamage) return;
        Status?.Apply(DebuffKind.Stunned, 5);
        _launchUntil = Time.time + .4f;
        if (!Status.Has(DebuffKind.Frozen)) SetMotionStopped(false);
        if (Rb != null) Rb.linearVelocity = Vector2.up * 7;
    }

    public void Defeat(PlayerStats owner = null) { if (CanTakeDamage) { DamageOwner = owner; RecordDamage(CurrentHealth); Die(); } }
    [Header("Enemy Variants")]
    public bool IsElite;
    [Min(1)] public float EliteSizeMultiplier = 1.15f;
    public Color EliteTint = new Color(.65f, .65f, .7f);
    [Tooltip("Off-screen spawns are protected until their sprite first enters the gameplay camera. No-camera fallback in seconds.")]
    [Min(0)] public float SpawnProtectionSeconds = 3f;
    public bool IsSpawnProtected { get; private set; }
    public bool CanTakeDamage => IsAlive && (!TutorialEnemy || _tutorialFrozen) && (!IsSpawnProtected || _itemDamage);
    public bool TutorialEnemy { get; private set; }
    public bool TutorialStopped => _tutorialFrozen;
    bool _tutorialFrozen;
    Vector2 _tutorialStop;
    public void ConfigureTutorial(Vector2 stop)
    {
        TutorialEnemy = true; MaxHealth = CurrentHealth = 2; XPValue = 0;
        _tutorialStop = stop;
        // This short scripted approach must not overshoot or get stuck on terrain.
        // Kinematic movement ignores static ledges; player collision is ignored by the lesson.
        if (Rb != null) { Rb.bodyType = RigidbodyType2D.Kinematic; Rb.linearVelocity = Vector2.zero; }
        if (HealthBarInstance != null) { HealthBarInstance.transform.SetParent(transform, true); HealthBarInstance.Initialize(transform, 2); HealthBarInstance.UpdateHealth(2); }
    }
    public void FreezeTutorial()
    {
        _tutorialFrozen = true; IsSpawnProtected = false;
        if (Rb != null) { Rb.linearVelocity = Vector2.zero; Rb.constraints = RigidbodyConstraints2D.FreezeAll; }
        var animator = GetComponent<Animator>(); if (animator != null) animator.speed = 0;
    }
    TankEnemy _protector;
    public TankEnemy Protector
    {
        get => _protector;
        internal set { _protector = value; UpdateColor(); }
    }
    public Collider2D BodyCollider { get; private set; }
    protected PlayerHealth TargetHealth;
    protected Collider2D TargetCollider;
    protected Camera GameplayCamera;
    Color _normalColor = Color.white;
    float _spawnProtectionUntil;
    Vector3 _spawnScale;
    Vector3 _unscaledSpawnScale;
    Color _unscaledSpawnColor;
    bool _initialized;
    public virtual string EnemyKind => this is TankEnemy ? "tank" : this is LobberEnemy ? "lobber" :
        this is BuzzerEnemy || this is FlyingEnemy ? "flying" : "ground";
    public string TipID => (IsElite ? "elite_" : "") + EnemyKind;
    protected virtual float HealthAtWave(int wave) => GameDifficulty.HealthAtWave(BaseHealth, wave);
    protected virtual float EliteHealthMultiplier => EnemyKind == "ground" ? 1.5f : EnemyKind == "lobber" ? 1.25f : 1f;
    protected virtual float SpeedAtSpawn => BaseSpeed * (IsElite && EnemyKind == "ground" ? .85f : 1f);
    [Header("Base Stats")]
    public float BaseSpeed = 3f;
    public float BaseHealth = 2f;
    public int DamageOnHit = 1;

    [Header("Rewards")]
    public int XPValue = 10;
    public GameObject CoinPrefab;
    [Tooltip("Min and Max coins to drop per kill")]
    public Vector2Int CoinDropRange = new Vector2Int(4, 6);

    [Header("Legacy Scaling (unused; health uses the wave table)")]
    public float HealthScaling = 0.1f;
    public float SpeedScaling = 0.05f;

    [Header("UI")]
    public GameObject HealthBarPrefab;

    [Header("Knockback Tuning")]
    public float KnockbackLinearThreshold = 4f;
    public float KnockbackSoftCapBonus = 8f;
    public float KnockbackSoftCapScale = 6f;
    [Range(0f, 1f)]
    public float KnockbackVerticalDamping = 0.2f;

    [Header("Freeze Visuals")]
    public Color FrozenColor = new Color(0.5f, 0.9f, 1f);

    public float MaxHealth { get; private set; }
    public bool IsAlive => !_isDead && CurrentHealth > 0f;

    protected float CurrentSpeed;
    protected float CurrentHealth;
    protected Transform PlayerTarget;
    protected Rigidbody2D Rb;
    protected SpriteRenderer SpriteRen;

    private bool _isDead = false;
    protected EnemyHealthBar HealthBarInstance;

    protected bool IsKnockedBack = false;
    public bool IsFrozen => Status != null && Status.Stopped;
    private float _originalSpeed;
    protected float MovementSpeedFactor => (Status != null ? Status.MovementMultiplier : 1) * PlayerStats.ProjectileSpeedFactor(transform.position);

    public virtual void Initialize(float waveDifficulty)
    {
        WorldCamera.Instance?.AllowEnemyThroughPlayerWalls(gameObject);
        float scaledHealth = HealthAtWave(Mathf.Max(1, (int)waveDifficulty)) * (IsElite ? EliteHealthMultiplier : 1f);
        MaxHealth = Mathf.Max(1, Mathf.Floor(scaledHealth));
        CurrentHealth = MaxHealth;
        _isDead = false;
        _fractionalDamage = 0;
        IsKnockedBack = false;
        _toxinRoutine = null; _toxinUntil = 0;
        Status = GetComponent<CombatStatus>() ?? gameObject.AddComponent<CombatStatus>();
        Status.Clear();
        SetMotionStopped(false);
        _launchUntil = 0;
        CombatTime = Time.time;

        // Starting HP stays whole after the team's missing-health effect.
        float missingPct = Mathf.Clamp(LocalCoopSession.TeamSabotage(), 0f, .95f);
        if (missingPct > 0f)
        {
            CurrentHealth = Mathf.Max(1, Mathf.Floor(MaxHealth * (1 - missingPct)));
        }

        _originalSpeed = SpeedAtSpawn * GameDifficulty.SpeedMultiplier;
        CurrentSpeed = _originalSpeed;

        Rb = GetComponent<Rigidbody2D>();
        SpriteRen = GetComponent<SpriteRenderer>();
        BodyCollider = GetComponent<Collider2D>();
        GameplayCamera = Camera.main;
        if (!_initialized)
        {
            _initialized = true;
            _unscaledSpawnScale = transform.localScale;
            _unscaledSpawnColor = SpriteRen != null ? SpriteRen.color : Color.white;
        }
        _spawnScale = _unscaledSpawnScale * (IsElite ? EliteSizeMultiplier : 1f);
        transform.localScale = _spawnScale;
        _normalColor = _unscaledSpawnColor;
        if (IsElite) _normalColor *= EliteTint;
        UpdateColor();
        IsSpawnProtected = SpawnProtectionSeconds > 0 && !IsInView(false);
        _spawnProtectionUntil = Time.time + SpawnProtectionSeconds;

        var nearestPlayer = LocalCoopSession.NearestAlive(transform.position, true);
        GameObject playerObj = nearestPlayer != null ? nearestPlayer.gameObject : null;
        if (playerObj != null)
        {
            PlayerTarget = playerObj.transform;
            TargetHealth = playerObj.GetComponent<PlayerHealth>();
            TargetCollider = playerObj.GetComponent<Collider2D>();
        }

        if (HealthBarPrefab != null && HealthBarInstance == null)
        {
            GameObject barObj = Instantiate(HealthBarPrefab, transform.position, Quaternion.identity);
            barObj.transform.SetParent(transform.parent);

            HealthBarInstance = barObj.GetComponent<EnemyHealthBar>();
            if (HealthBarInstance != null) HealthBarInstance.Initialize(transform, MaxHealth);
            // 1.4.11: also set the bar to the (potentially reduced) starting HP
            if (HealthBarInstance != null) HealthBarInstance.UpdateHealth(CurrentHealth);
        }
        else if (HealthBarInstance != null)
        {
            HealthBarInstance.Initialize(transform, MaxHealth);
            HealthBarInstance.UpdateHealth(CurrentHealth);
        }
    }

    protected virtual void Update()
    {
        if (!IsAlive) return;
        CombatTime += Time.deltaTime * (Status != null ? Status.AttackMultiplier : 1);
        UpdateColor();
        if (Time.time >= _nextRetarget || TargetHealth == null || TargetHealth.IsDead)
        {
            _nextRetarget = Time.time + .2f;
            var target = LocalCoopSession.NearestAlive(transform.position, true);
            PlayerTarget = target != null ? target.transform : null;
            TargetHealth = target != null ? target.GetComponent<PlayerHealth>() : null;
            TargetCollider = target != null ? target.GetComponent<Collider2D>() : null;
        }
        if (IsSpawnProtected && (IsInView(false) || (GameplayCamera == null && Time.time >= _spawnProtectionUntil)))
            IsSpawnProtected = false;
        if (EnemyTipUI.Instance != null) EnemyTipUI.Instance.Observe(this);
    }

    public bool IsInView(bool fully)
    {
        if (GameplayCamera == null) return false;
        Bounds bounds = SpriteRen != null ? SpriteRen.bounds : BodyCollider != null ? BodyCollider.bounds : new Bounds(transform.position, Vector3.zero);
        Vector3 min = GameplayCamera.WorldToViewportPoint(bounds.min);
        Vector3 max = GameplayCamera.WorldToViewportPoint(bounds.max);
        if (min.z <= 0 || max.z <= 0) return false;
        return fully ? min.x >= 0 && max.x <= 1 && min.y >= 0 && max.y <= 1 :
            max.x >= .01f && min.x <= .99f && max.y >= .01f && min.y <= .99f;
    }

    // Collider-edge distance agrees with solid-body contact, even when the player stands still.
    protected bool PlayerInMeleeRange(float reach, float height)
    {
        if (TargetHealth == null || TargetHealth.IsDead || TargetCollider == null || BodyCollider == null) return false;
        Bounds own = BodyCollider.bounds, target = TargetCollider.bounds;
        float horizontalGap = Mathf.Max(0, Mathf.Abs(own.center.x - target.center.x) - own.extents.x - target.extents.x);
        float verticalGap = Mathf.Max(0, Mathf.Abs(own.center.y - target.center.y) - own.extents.y - target.extents.y);
        return horizontalGap <= Mathf.Max(0, reach) && verticalGap <= Mathf.Max(.05f, height * .25f);
    }

    void FixedUpdate()
    {
        if (_tutorialFrozen) return;
        if (_isDead) return;
        SetMotionStopped(IsFrozen && (Status.Has(DebuffKind.Frozen) || Time.time >= _launchUntil));
        if (IsKnockedBack && !IsFrozen) return;
        if (TutorialEnemy)
        {
            Vector2 position = Rb != null ? Rb.position : (Vector2)transform.position;
            if (Vector2.Distance(position, _tutorialStop) < .015f) { FreezeTutorial(); return; }
            Vector2 next = Vector2.MoveTowards(position, _tutorialStop, Mathf.Max(2, CurrentSpeed) * Time.fixedDeltaTime);
            if (Rb != null) Rb.MovePosition(next); else transform.position = next;
            FacePlayer();
            return;
        }

        if (IsFrozen)
        {
            if (Rb != null && (Status.Has(DebuffKind.Frozen) || Time.time >= _launchUntil)) Rb.linearVelocity = Vector2.zero;
            return;
        }

        CurrentSpeed = _originalSpeed * (Status != null ? Status.MovementMultiplier : 1);
        Move();
        FacePlayer();

        // 1.4.11: Apply slowing aura passively if player has it
        ApplySlowingAuraIfNearby();
    }

    /// <summary>
    /// 1.4.11: Slowing Aura is a passive zone around the player that slows enemies inside.
    /// Implemented here in EnemyBase rather than a separate aura controller so every enemy 
    /// type respects it automatically.
    /// </summary>
    void ApplySlowingAuraIfNearby()
    {
        float factor = PlayerStats.ProjectileSpeedFactor(transform.position);
        if (Rb != null) Rb.linearVelocity = new Vector2(Rb.linearVelocity.x * factor, Rb.linearVelocity.y);
    }

    void SetMotionStopped(bool stopped)
    {
        if (Rb == null || stopped == _motionStopped) return;
        if (stopped)
        {
            _movingConstraints = Rb.constraints;
            Rb.linearVelocity = Vector2.zero;
            Rb.constraints = RigidbodyConstraints2D.FreezeAll;
        }
        else Rb.constraints = _movingConstraints;
        _motionStopped = stopped;
    }

    protected abstract void Move();

    protected void FacePlayer()
    {
        if (PlayerTarget == null) return;

        if (PlayerTarget.position.x > transform.position.x)
            transform.localScale = new Vector3(-Mathf.Abs(_spawnScale.x), _spawnScale.y, _spawnScale.z);
        else
            transform.localScale = new Vector3(Mathf.Abs(_spawnScale.x), _spawnScale.y, _spawnScale.z);
    }

    public virtual void TakeDamage(int damage) { TakeDamage(damage, PlayerStats.Instance); }
    public void TakeDamage(int damage, PlayerStats owner)
    {
        if (!_itemDamage && owner != null && owner.CardsSuppressed) return;
        if (!CanTakeDamage || damage <= 0) return;
        DamageOwner = owner;
        ReceiveDamage(damage * (IsMarked ? 2 : 1));
    }
    void RecordDamage(float amount)
    {
        var player = DamageOwner != null ? DamageOwner.GetComponent<LocalPlayer>() : null;
        if (player != null) player.DamageDealt += Mathf.Max(0, amount);
    }

    protected virtual void ReceiveDamage(float damage)
    {
        if (!CanTakeDamage || damage <= 0) return;
        if (Protector != null && Protector.CanTakeDamage && Protector != this)
        {
            float redirected = damage * .5f;
            damage -= redirected;
            Protector.AbsorbDamage(redirected, DamageOwner);
        }
        ApplyHealthDamage(damage);
    }

    protected void ApplyHealthDamage(float damage)
    {
        if (!CanTakeDamage || damage <= 0) return;
        RecordDamage(Mathf.Min(CurrentHealth, damage));
        CurrentHealth = Mathf.Max(0, CurrentHealth - damage);
        if (HealthBarInstance != null) HealthBarInstance.UpdateHealth(CurrentHealth);
        if (gameObject.activeInHierarchy) StartCoroutine(FlashColor(Color.white));
        if (CurrentHealth <= 0) Die();
    }

    public void ApplyKnockback(Vector2 forceVector)
    {
        if (!CanTakeDamage || Rb == null) return;
        if (IsFrozen) return;

        float rawKnockback = forceVector.magnitude;
        if (rawKnockback < 0.001f) return;

        Vector2 direction = forceVector.normalized;
        direction = new Vector2(direction.x, direction.y * KnockbackVerticalDamping);

        if (direction.sqrMagnitude > 0.001f)
        {
            direction = direction.normalized;
        }
        else
        {
            if (PlayerTarget != null)
            {
                direction = new Vector2(Mathf.Sign(transform.position.x - PlayerTarget.position.x), 0f);
            }
            else
            {
                direction = Vector2.right;
            }
        }

        float finalMagnitude;
        if (rawKnockback <= KnockbackLinearThreshold)
        {
            finalMagnitude = rawKnockback;
        }
        else
        {
            float excess = rawKnockback - KnockbackLinearThreshold;
            float bonusKnockback = KnockbackSoftCapBonus * (excess / (excess + KnockbackSoftCapScale));
            finalMagnitude = KnockbackLinearThreshold + bonusKnockback;
        }

        Vector2 finalForce = direction * finalMagnitude;

        Rb.linearVelocity = Vector2.zero;
        Rb.AddForce(finalForce, ForceMode2D.Impulse);

        StartCoroutine(KnockbackRoutine());
    }

    public void ApplyPoison(float duration, PlayerStats owner = null) => Status?.Apply(DebuffKind.Poison, duration, owner);
    public void ApplySlow(float slowFactor) => Status?.Apply(DebuffKind.Chilled, 3);
    public void ApplyFreeze(float duration) => Status?.Apply(DebuffKind.Frozen, duration);
    public void ApplyAbsoluteZero(float duration) => Status?.AbsoluteZero(duration);
    public void ApplyBleeding(PlayerStats owner) => Status?.Apply(DebuffKind.Bleeding, 1, owner);

    Coroutine _toxinRoutine;
    float _toxinUntil;
    PlayerStats _toxinOwner;
    public void ApplyDeadlyToxin(PlayerStats owner = null)
    {
        if (!CanTakeDamage) return;
        _toxinOwner = owner; _toxinUntil = Time.time + 3;
        ApplyPoison(3, owner);
        if (_toxinRoutine == null) _toxinRoutine = StartCoroutine(DeadlyToxinRoutine());
    }
    IEnumerator DeadlyToxinRoutine()
    {
        while (IsAlive && Time.time < _toxinUntil - .001f)
        {
            yield return new WaitForSeconds(1);
            if (IsAlive && Random.value < .1f) Nearest(transform.position, this)?.ApplyDeadlyToxin(_toxinOwner);
        }
        _toxinRoutine = null;
    }

    protected void UpdateColor()
    {
        if (SpriteRen == null) return;

        if (IsFrozen) SpriteRen.color = FrozenColor;
        else if (Status != null && Status.Has(DebuffKind.Poison)) SpriteRen.color = Color.green;
        else if (Status != null && Status.Has(DebuffKind.Chilled)) SpriteRen.color = Color.cyan;
        else SpriteRen.color = Protector != null ? _normalColor * new Color(.75f, .88f, 1f) : _normalColor;
    }

    IEnumerator KnockbackRoutine()
    {
        IsKnockedBack = true;
        yield return new WaitForSeconds(0.2f);
        IsKnockedBack = false;
        if (Rb != null) Rb.linearVelocity = Vector2.zero;
    }

    IEnumerator FlashColor(Color flashColor)
    {
        if (SpriteRen != null)
        {
            Color before = SpriteRen.color;
            SpriteRen.color = flashColor;
            yield return new WaitForSeconds(0.1f);
            UpdateColor();
        }
    }

    protected virtual void Die()
    {
        if (!BeginDeath()) return;
        CompleteDeath();
    }

    protected bool BeginDeath()
    {
        if (_isDead) return false;
        _isDead = true;
        var killer = DamageOwner != null ? DamageOwner.GetComponent<LocalPlayer>() : null;
        if (killer != null) killer.Kills++;
        CurrentHealth = 0;
        ActiveEnemies.Remove(this);
        StopAllCoroutines();
        SetMotionStopped(false);
        Status?.Clear();
        CancelInvoke();
        if (Protector != null) Protector.OnProtectedEnemyKilled(this);
        Protector = null;
        if (HealthBarInstance != null) Destroy(HealthBarInstance.gameObject);
        return true;
    }

    protected void CompleteDeath()
    {
        if (TutorialEnemy)
        {
            DropCoins();
            TutorialDirector.Instance?.PracticeEnemyDefeated();
            Destroy(gameObject); return;
        }
        ItemPickup.TryDrop(transform.position, IsElite, DamageOwner);
        DailyQuests.RecordRun(DailyQuestKind.Kills, 1);

        if (LevelManager.Instance != null)
            LevelManager.Instance.AddXP(XPValue * (IsElite ? 1.25f : 1f));

        if (DamageOwner != null)
            DamageOwner.RegisterEnemyKill();

        DropCoins();

        if (WaveManager.Instance != null)
            WaveManager.Instance.OnEnemyKilled();

        Destroy(gameObject);
    }

    void DropCoins()
    {
        if (CoinPrefab != null && !PlayerItems.SuppressEnemyCoins)
        {
            int baseAmount = Random.Range(CoinDropRange.x, CoinDropRange.y + 1);

            float mult = 1.0f;
            if (DamageOwner != null) mult = DamageOwner.CoinDropMultiplier;

            int finalAmount = Mathf.FloorToInt(baseAmount * mult * (IsElite ? 2f : 1f));
            if (finalAmount < 1) finalAmount = 1;

            for (int i = 0; i < finalAmount; i++)
                Instantiate(CoinPrefab, transform.position, Quaternion.identity);
        }
    }
}

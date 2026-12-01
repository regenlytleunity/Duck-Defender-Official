using UnityEngine;
using System.Collections;

/// <summary>
/// 1.4.11 — REBUILT ON TOP OF ORIGINAL.
/// 
/// All the visual/movement logic from the original is preserved exactly:
/// - velocity applied in OnEnable from transform.right (this is what made the original work)
/// - sprite rotation updated every frame in Update() based on velocity (preserves correct facing)
/// - SetVisualScale uses _defaultLocalScale baseline (preserves Initialize-resets-scale behavior)
/// 
/// 1.4.11 ADDITIONS (surgical):
/// - BallisticData.CanAirburst flag (defaults false; WeaponPlayer sets true for normal feathers only)
/// - Airburst callback to WeaponPlayer.SpawnAirburst on enemy hit if CanAirburst is true
/// - All AudioManager.Instance calls null-checked
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class Projectile : MonoBehaviour
{
    [System.Serializable]
    public struct BallisticData
    {
        public int Damage;
        public float DamageMultiplier;
        public float Speed;
        public float Knockback;
        public int PierceCount;
        public int RicochetCount;
        public float HomingSpeed;
        public float CritChance;
        public float ExplosionRadius;

        public float ProximityScaling;
        public float PoisonDamage;
        public float IceSlowFactor;
        public float ProjectileGravity;

        public bool IsHealingFeather;
        public int HealAmount;

        public bool IsFrostyFeather;
        public float FreezeDuration;

        public bool IsPoisonFeather;
        public float PoisonDPS;
        public float PoisonDuration;

        public bool IsMetalFeather;
        public float BonusKnockback;

        public bool IsExplosiveFeather;
        public bool IsBuckshotPellet;

        public float Lifetime;

        // Primary feathers can airburst. Child feathers and non-feather needles cannot recurse.
        public bool CanAirburst;
        public bool SuppressHitEffect;
        public CardAscension Variant;
        public float DamageRatio;
        public float LocalDamageBonus;
        public bool NonFeather;
        public bool MarkTarget;
        public bool InfinitePierce;
        public int IgnoreEnemyID;
    }

    public BallisticData Stats;
    public PlayerStats OwnerStats { get; private set; }

    [Header("Default Lifetime")]
    [Tooltip("Lifetime in seconds if BallisticData.Lifetime is 0 (the standard case).")]
    public float DefaultLifetime = 6.0f;

    [Header("Visual FX")]
    public GameObject HitEffectPrefab;
    public GameObject ExplosionPrefab;
    public Sprite TungstenSprite;
    public Sprite NeedleSprite;
    Sprite _defaultSprite;

    [Header("Sprite Orientation")]
    public float SpriteAngleOffset = -90f;

    [Header("Ricochet Falloff")]
    [Range(0f, 1f)]
    public float RicochetDamageFalloff = 0.5f;

    [Tooltip("Speed multiplier applied each bounce. 1.0 = full speed preserved.")]
    [Range(0f, 1f)]
    public float RicochetSpeedFalloff = 1.0f;

    [Header("Homing Settings")]
    public float HomingForwardBias = 2f;

    private float _lifeTimer;
    private int _pierceLeft;
    private int _ricochetLeft;

    private float _currentDamageMultiplier = 1f;
    private float _currentSpeedMultiplier = 1f;

    private Transform _target;
    private Rigidbody2D _rb;
    private Vector3 _spawnPosition;
    private SpriteRenderer _spriteRenderer;
    private Animator _animator;
    private bool _animatorEnabled;
    private bool _cached;
    private ObjectPooler _poolOwner;

    private Vector3 _defaultLocalScale = Vector3.one;

    private bool _needsDelayedRetarget = false;

    private System.Collections.Generic.HashSet<int> _hitEnemyIDs = new System.Collections.Generic.HashSet<int>();

    // Runtime-only electric state. Initialize clears it before every pooled reuse.
    private int _electricDamage;
    private int _electricChainCount;
    private float _electricChainRadius;
    private bool _electricHitResolved;
    private WeaponPlayer _electricOwner;
    bool _lingering;
    bool _eruptionSpawned;
    readonly System.Collections.Generic.List<RaycastHit2D> _instantHits = new System.Collections.Generic.List<RaycastHit2D>(32);
    private readonly System.Collections.Generic.List<Collider2D> _electricOverlapResults =
        new System.Collections.Generic.List<Collider2D>(32);
    readonly System.Collections.Generic.List<EnemyBase> _areaEnemies = new System.Collections.Generic.List<EnemyBase>();

    void Awake()
    {
        if (_cached) return;
        _cached = true;
        _rb = GetComponent<Rigidbody2D>();
        _spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        _animator = GetComponentInChildren<Animator>(true);
        _animatorEnabled = _animator != null && _animator.enabled;
        if (_spriteRenderer != null) _defaultSprite = _spriteRenderer.sprite;
        _defaultLocalScale = transform.localScale;
    }

    public void Initialize(BallisticData incomingStats, PlayerStats owner = null)
    {
        // Pool growth may return an object whose Awake has not run yet.
        if (_rb == null) Awake();
        OwnerStats = owner != null ? owner : PlayerStats.Instance;
        Stats = incomingStats;
        if (!Stats.NonFeather && OwnerStats != null && OwnerStats.FeatherSize > 1f)
            Stats.ProjectileGravity = Mathf.Max(1f, Stats.ProjectileGravity);
        Stats.PierceCount = Mathf.Max(0, Stats.PierceCount);
        Stats.RicochetCount = Mathf.Max(0, Stats.RicochetCount);
        Stats.CritChance = Mathf.Clamp01(Stats.CritChance);
        Stats.HealAmount = Mathf.Max(0, Stats.HealAmount);
        bool usesSpecialSprite = Stats.Variant == CardAscension.Tungsten && TungstenSprite != null || Stats.NonFeather && NeedleSprite != null;
        if (_animator != null) _animator.enabled = _animatorEnabled && !usesSpecialSprite;
        if (_spriteRenderer != null)
            _spriteRenderer.sprite = Stats.Variant == CardAscension.Tungsten && TungstenSprite != null ? TungstenSprite
                : Stats.NonFeather && NeedleSprite != null ? NeedleSprite : _defaultSprite;
        _pierceLeft = Stats.PierceCount;
        _ricochetLeft = Stats.RicochetCount;

        _lifeTimer = (Stats.Lifetime > 0f) ? Stats.Lifetime : DefaultLifetime;

        _spawnPosition = transform.position;
        _hitEnemyIDs.Clear();
        if (Stats.IgnoreEnemyID != 0) _hitEnemyIDs.Add(Stats.IgnoreEnemyID);
        _lingering = false;
        _eruptionSpawned = false;
        _electricDamage = 0;
        _electricChainCount = 0;
        _electricChainRadius = 0f;
        _electricHitResolved = false;
        _electricOwner = null;
        _electricOverlapResults.Clear();

        _target = null;
        _currentDamageMultiplier = 1f;
        _currentSpeedMultiplier = 1f;
        _needsDelayedRetarget = false;

        _rb.gravityScale = Stats.ProjectileGravity;
        _rb.angularVelocity = 0;

        // Reset scale to prefab default. SetVisualScale() may be called after to override.
        transform.localScale = _defaultLocalScale;

        if (Stats.HomingSpeed > 0 && !Stats.IsBuckshotPellet)
        {
            FindNearestTargetInFront();

            if (_target == null)
            {
                _needsDelayedRetarget = true;
            }
        }
    }

    /// <summary>
    /// Sets visual scale. Must be called AFTER Initialize() since Initialize resets scale.
    /// Used by WeaponPlayer for buckshot pellets, airburst sub-feathers, mini gun feathers,
    /// and 1.4.11 Big Feathers.
    /// </summary>
    public void SetVisualScale(float scale)
    {
        transform.localScale = _defaultLocalScale * scale;
    }

    void OnEnable()
    {
        // This is the key line that makes the original work:
        // velocity is applied here, AFTER the GameObject is active AND the rotation has been set by WeaponPlayer.
        if (_rb != null && Stats.Speed > 0)
        {
            _rb.linearVelocity = transform.right * Stats.Speed;
        }

        if (_needsDelayedRetarget)
        {
            _needsDelayedRetarget = false;
            StartCoroutine(DelayedTargetAcquisition());
        }
        if (OwnerStats != null && !Stats.NonFeather && OwnerStats.HasAscension(CardAscension.QuantumLeap))
            TraceInstant();
    }

    internal void AssignPool(ObjectPooler owner) { _poolOwner = owner; }

    void OnDisable()
    {
        StopAllCoroutines();
        _target = null;
        if (_rb != null) _rb.linearVelocity = Vector2.zero;
        if (_poolOwner != null) _poolOwner.ReturnPlayerProjectile(gameObject);
    }

    IEnumerator DelayedTargetAcquisition()
    {
        yield return new WaitForSeconds(0.1f);

        if (_target == null && Stats.HomingSpeed > 0 && gameObject.activeInHierarchy)
        {
            FindNearestTargetByProximity();
        }
    }

    void Update()
    {
        if (OwnerStats != null && OwnerStats.CardsSuppressed) { SilentDeactivate(); return; }
        if (_lingering) { _lifeTimer -= Time.deltaTime; if (_lifeTimer <= 0) Deactivate(); return; }
        if (Stats.HomingSpeed > 0 && _target != null && !Stats.IsBuckshotPellet)
        {
            if (_target.gameObject.activeInHierarchy)
            {
                Vector2 direction = ((Vector2)_target.position - _rb.position).normalized;
                float currentSpeed = Stats.Speed * _currentSpeedMultiplier;
                Vector2 newVelocity = Vector3.RotateTowards(
                    _rb.linearVelocity,
                    direction,
                    Stats.HomingSpeed * Time.deltaTime,
                    0f
                );
                _rb.linearVelocity = newVelocity.normalized * currentSpeed;
            }
            else
            {
                _target = null;
            }
        }

        // Visual rotation: update sprite rotation every frame from velocity direction.
        // This is what makes the feather visually point where it's flying. PRESERVED FROM ORIGINAL.
        if (_rb.linearVelocity != Vector2.zero)
        {
            float angle = Mathf.Atan2(_rb.linearVelocity.y, _rb.linearVelocity.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.AngleAxis(angle + SpriteAngleOffset, Vector3.forward);
        }

        _lifeTimer -= Time.deltaTime;
        if (_lifeTimer <= 0) Deactivate();
    }

    void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.TryGetComponent<TutorialTarget>(out var practiceTarget))
        { practiceTarget.Hit(); SilentDeactivate(); return; }
        if (OwnerStats != null && OwnerStats.CardsSuppressed) { SilentDeactivate(); return; }
        if (collision.CompareTag("OutOfBounds"))
        {
            SilentDeactivate();
            return;
        }

        if (_electricChainCount > 0 && !collision.CompareTag("Ground"))
        {
            // Resolve by EnemyBase, so multiple child colliders cannot produce duplicate hits.
            EnemyBase electricTarget = collision.GetComponentInParent<EnemyBase>();
            if (electricTarget != null && electricTarget.isActiveAndEnabled &&
                electricTarget.CompareTag("Enemy") && electricTarget.IsAlive)
                HitElectricChain(electricTarget);
            return;
        }

        var hitOwner = collision.GetComponentInParent<EnemyBase>();
        if (hitOwner != null)
        {
            int enemyID = hitOwner.GetInstanceID();
            if (_hitEnemyIDs.Contains(enemyID)) return;

            EnemyBase enemy = hitOwner;
            if (enemy != null && enemy.IsAlive)
            {
                _hitEnemyIDs.Add(enemyID);
                HitEnemy(enemy);
            }
        }
        else if (collision.CompareTag("Ground"))
        {
            HandleGroundCollision();
        }
    }

    void HitEnemy(EnemyBase enemy)
    {
        // 1.4.11 PATCH: null-check AudioManager
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX("Feather_Hit_Enemy");
        }

        float baseMult = Stats.DamageMultiplier > 0 ? Stats.DamageMultiplier : 1.0f;

        float ratio = (Stats.DamageRatio > 0 ? Stats.DamageRatio : 1f) * _currentDamageMultiplier;
        float damage = OwnerStats != null
            ? OwnerStats.CalculateDamage(Stats.Damage, !Stats.NonFeather, ratio, baseMult - 1f + Stats.LocalDamageBonus)
            : Stats.Damage * baseMult * ratio;
        int baseDamage = Mathf.Max(1, Mathf.RoundToInt(damage));

        int damageToDeal = baseDamage;

        bool isCrit = !enemy.IsMarked && !Stats.NonFeather && Random.value < Stats.CritChance;
        if (isCrit) damageToDeal *= 2;

        // Existing Marked is doubled by EnemyBase for every direct attacker, exactly once.
        bool marked = enemy.IsMarked;
        enemy.TakeDamage(damageToDeal, OwnerStats);
        if (marked) { damageToDeal *= 2; isCrit = true; }
        if (Stats.MarkTarget) enemy.IsMarked = true;

        float knockbackForce = Stats.Knockback;
        if (Stats.IsMetalFeather) knockbackForce += Stats.BonusKnockback;
        enemy.ApplyKnockback(_rb.linearVelocity.normalized * knockbackForce);

        if (Stats.IsFrostyFeather && Stats.FreezeDuration > 0)
        {
            if (Stats.Variant == CardAscension.AbsoluteZero) enemy.ApplyAbsoluteZero(Stats.FreezeDuration);
            else enemy.ApplyFreeze(Stats.FreezeDuration);
        }

        if (Stats.IsPoisonFeather)
        {
            if (Stats.Variant == CardAscension.DeadlyToxin) enemy.ApplyDeadlyToxin(OwnerStats);
            else enemy.ApplyPoison(Stats.PoisonDuration > 0 ? Stats.PoisonDuration : 2, OwnerStats);
        }

        if (!Stats.IsPoisonFeather && Stats.PoisonDamage > 0) enemy.ApplyPoison(3, OwnerStats);
        if (!Stats.IsFrostyFeather && Stats.IceSlowFactor > 0) enemy.ApplySlow(Stats.IceSlowFactor);

        if (Stats.IsHealingFeather && Stats.Variant == CardAscension.Vampire) enemy.ApplyBleeding(OwnerStats);
        if (Stats.IsHealingFeather && Stats.HealAmount > 0)
        {
            PlayerHealth ph = OwnerStats != null ? OwnerStats.GetComponent<PlayerHealth>() : null;
            if (ph != null)
            {
                ph.Heal(Stats.HealAmount);
            }
        }

        SpawnEffect();

        if (Stats.ExplosionRadius > 0)
        {
            Explode();
        }

        // === 1.4.11 AIRBURST ===
        // Spawn airburst sub-feathers behind the enemy on hit, if this is a normal feather
        // and the player has the Airburst upgrade. Only normal feathers airburst (CanAirburst).
        if (Stats.CanAirburst && OwnerStats != null && OwnerStats.AirburstFeatherCount > 0)
        {
            WeaponPlayer wp = OwnerStats.GetComponent<WeaponPlayer>();
            if (wp != null)
            {
                Vector3 incomingDir = _rb.linearVelocity.normalized;
                if (incomingDir.sqrMagnitude < 0.01f) incomingDir = transform.right;
                wp.SpawnAirburst(enemy.transform.position, incomingDir, Stats.Damage, baseMult, enemy.GetInstanceID());
            }
        }

        if (Stats.IsBuckshotPellet)
        {
            Deactivate();
            if (GameUI.Instance != null)
            {
                GameUI.Instance.ShowDamagePopup(enemy.transform.position, damageToDeal, isCrit);
            }
            return;
        }

        if (_lingering || Stats.InfinitePierce) return;
        if (_pierceLeft > 0)
        {
            _pierceLeft--;
        }
        else if (_ricochetLeft > 0)
        {
            _ricochetLeft--;

            ApplyBounceScaling();
            if (_lingering) return;

            Transform nextTarget = FindNearestEnemyExcluding();

            if (nextTarget != null)
            {
                Vector2 bounceDir = ((Vector2)nextTarget.position - (Vector2)transform.position).normalized;
                _rb.linearVelocity = bounceDir * (Stats.Speed * _currentSpeedMultiplier);
                _target = nextTarget;
            }
            else
            {
                Vector2 v = _rb.linearVelocity;
                float bounceSpeed = Stats.Speed * _currentSpeedMultiplier;
                _rb.linearVelocity = new Vector2(-v.x, Mathf.Abs(v.y) + bounceSpeed * 0.5f).normalized * bounceSpeed;
                _target = null;
            }
        }
        else
        {
            Deactivate();
        }

        if (GameUI.Instance != null)
        {
            GameUI.Instance.ShowDamagePopup(enemy.transform.position, damageToDeal, isCrit);
        }
    }

    public void ConfigureElectricChain(int damage, int chainCount, float radius, WeaponPlayer owner)
    {
        _electricDamage = Mathf.Max(1, damage);
        _electricChainCount = Mathf.Max(1, chainCount);
        _electricChainRadius = Mathf.Max(0.1f, radius);
        _electricOwner = owner;
    }

    void HitElectricChain(EnemyBase firstTarget)
    {
        if (_electricHitResolved) return;
        _electricHitResolved = true;
        if (_electricOwner != null && OwnerStats != null && OwnerStats.AirburstFeatherCount > 0)
            _electricOwner.SpawnAirburst(firstTarget.transform.position, _rb.linearVelocity.normalized,
                _electricOwner.CurrentStats.Damage, _electricOwner.CurrentStats.DamageMultiplier, firstTarget.GetInstanceID());
        if (AudioManager.Instance != null) AudioManager.Instance.PlaySFX("Feather_Hit_Enemy");
        if (Stats.Variant == CardAscension.Supercharged)
        {
            if (_electricOwner != null) _electricOwner.ShowElectricChain(firstTarget.transform.position + Vector3.up * 15, firstTarget.transform.position);
            firstTarget.TakeDamage(Mathf.CeilToInt(firstTarget.MaxHealth), OwnerStats);
            Deactivate();
            return;
        }

        EnemyBase target = firstTarget;
        float damage = _electricDamage;
        Vector3 previousPosition = target.transform.position;

        // The initial hit plus up to N ADDITIONAL enemies, all resolved in this call (no travel delay).
        for (int hitIndex = 0; hitIndex <= _electricChainCount && target != null; hitIndex++)
        {
            Vector3 hitPosition = target.transform.position;
            _hitEnemyIDs.Add(target.GetInstanceID());

            if (hitIndex > 0 && _electricOwner != null)
                _electricOwner.ShowElectricChain(previousPosition, hitPosition);

            // Keep the unrounded falloff for the next hop. EnemyBase's damage API uses whole HP.
            int hitDamage = Mathf.Max(1, Mathf.RoundToInt(damage));
            bool marked = target.IsMarked;
            bool critical = !marked && Random.value < Stats.CritChance;
            if (critical) hitDamage *= 2;
            target.TakeDamage(hitDamage, OwnerStats);
            if (marked) hitDamage *= 2; // EnemyBase already applied the guaranteed critical hit.
            if (GameUI.Instance != null) GameUI.Instance.ShowDamagePopup(hitPosition, hitDamage, false);

            if (hitIndex == _electricChainCount) break;
            previousPosition = hitPosition; // Captured before damage, even if this enemy died.
            target = FindElectricChainTarget(hitPosition);
            damage *= 0.5f;
        }

        SpawnEffect();
        Deactivate();
    }

    EnemyBase FindElectricChainTarget(Vector3 origin)
    {
        // Reuse a growable result list: crowded waves are not truncated by a fixed-size buffer.
        ContactFilter2D filter = new ContactFilter2D().NoFilter();
        Physics2D.OverlapCircle(origin, _electricChainRadius, filter, _electricOverlapResults);
        EnemyBase nearest = null;
        float nearestDistance = _electricChainRadius * _electricChainRadius;

        foreach (var collider in _electricOverlapResults)
        {
            EnemyBase candidate = collider.GetComponentInParent<EnemyBase>();
            if (candidate == null || !candidate.isActiveAndEnabled || !candidate.IsAlive) continue;
            if (!candidate.CompareTag("Enemy") || _hitEnemyIDs.Contains(candidate.GetInstanceID())) continue;

            float distance = ((Vector2)candidate.transform.position - (Vector2)origin).sqrMagnitude;
            if (distance > nearestDistance) continue;
            nearestDistance = distance;
            nearest = candidate;
        }

        return nearest;
    }

    void HandleGroundCollision()
    {
        if (_lingering) return;
        // 1.4.11 PATCH: null-check AudioManager
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX("Feather_Hit_Ground");
        }

        if (Stats.IsBuckshotPellet)
        {
            SpawnEffect();
            Deactivate();
            return;
        }

        if (_ricochetLeft > 0)
        {
            _ricochetLeft--;

            ApplyBounceScaling();
            if (_lingering) return;

            RaycastHit2D hit = Physics2D.Raycast(transform.position, -_rb.linearVelocity, 1.0f, LayerMask.GetMask("Ground"));
            if (hit.collider != null)
            {
                Vector2 reflected = Vector2.Reflect(_rb.linearVelocity, hit.normal);
                _rb.linearVelocity = reflected.normalized * (Stats.Speed * _currentSpeedMultiplier);
            }
            else
            {
                Vector2 v = _rb.linearVelocity;
                _rb.linearVelocity = new Vector2(v.x, -v.y).normalized * (Stats.Speed * _currentSpeedMultiplier);
            }
        }
        else
        {
            if (Stats.ExplosionRadius > 0) Explode();
            SpawnEffect();
            Deactivate();
        }
    }

    void Explode()
    {
        float actualRadius = Stats.ExplosionRadius;
        if (Stats.Variant == CardAscension.Volcano && !_eruptionSpawned)
        {
            _eruptionSpawned = true;
            if (OwnerStats != null) OwnerStats.GetComponent<AscensionEffects>()?.Erupt(transform.position, actualRadius, ExplosionPrefab);
        }

        ObjectPooler.SpawnEffect(ExplosionPrefab, transform.position, Quaternion.identity, actualRadius);

        float baseMult = Stats.DamageMultiplier > 0 ? Stats.DamageMultiplier : 1f;
        float boomDamage = OwnerStats != null
            ? OwnerStats.CalculateDamage(Stats.Damage, false, .5f * _currentDamageMultiplier, baseMult - 1)
            : Stats.Damage * .5f * baseMult * _currentDamageMultiplier;
        EnemyBase.CopyActiveEnemies(_areaEnemies);
        foreach (var enemy in _areaEnemies)
            if (enemy != null && enemy.IsAlive && ((Vector2)enemy.transform.position - (Vector2)transform.position).sqrMagnitude <= actualRadius * actualRadius)
                enemy.TakeFractionalDamage(boomDamage, OwnerStats);
    }

    void ApplyBounceScaling()
    {
        if (Stats.Variant == CardAscension.Tungsten)
        {
            if (_ricochetLeft <= 0)
            {
                _lingering = true; _lifeTimer = 1f;
                _rb.linearVelocity = Vector2.zero; _rb.gravityScale = 0;
            }
            return;
        }
        float loss = OwnerStats != null ? OwnerStats.RicochetDamageLoss : .5f;
        _currentDamageMultiplier *= 1f - Mathf.Clamp01(loss);
        _currentSpeedMultiplier *= 1.5f;
    }

    void TraceInstant()
    {
        Vector2 origin = transform.position;
        Vector2 direction = transform.right;
        float remaining = Mathf.Max(30, Stats.Speed * _lifeTimer);
        ContactFilter2D filter = new ContactFilter2D().NoFilter();
        for (int segment = 0; segment < 32 && gameObject.activeSelf && !_lingering; segment++)
        {
            Physics2D.Raycast(origin, direction, filter, _instantHits, remaining);
            bool found = false;
            foreach (var hit in _instantHits)
            {
                if (hit.collider == null || hit.collider.gameObject == gameObject) continue;
                var enemy = hit.collider.GetComponentInParent<EnemyBase>();
                bool ground = hit.collider.CompareTag("Ground");
                if (!ground && (enemy == null || !enemy.IsAlive || _hitEnemyIDs.Contains(enemy.GetInstanceID()))) continue;
                transform.position = hit.point;
                _rb.linearVelocity = direction * Stats.Speed * _currentSpeedMultiplier;
                if (ground)
                {
                    if (_ricochetLeft > 0)
                    {
                        _ricochetLeft--; ApplyBounceScaling();
                        direction = Vector2.Reflect(direction, hit.normal);
                    }
                    else { if (Stats.ExplosionRadius > 0) Explode(); Deactivate(); }
                }
                else if (_electricChainCount > 0) HitElectricChain(enemy);
                else
                {
                    _hitEnemyIDs.Add(enemy.GetInstanceID()); HitEnemy(enemy);
                    if (_rb.linearVelocity.sqrMagnitude > 0) direction = _rb.linearVelocity.normalized;
                }
                remaining -= hit.distance + .02f;
                origin = hit.point + direction * .02f;
                found = true;
                break;
            }
            if (!found || remaining <= 0) break;
        }
        if (!_lingering) Deactivate();
    }

    void FindNearestTargetInFront()
    {
        float bestScore = Mathf.Infinity;
        _target = null;
        Vector2 forward = transform.right;
        foreach (var enemy in EnemyBase.ActiveEnemies)
        {
            if (enemy == null || !enemy.IsAlive || _hitEnemyIDs.Contains(enemy.GetInstanceID())) continue;
            Vector2 delta = (Vector2)enemy.transform.position - (Vector2)transform.position;
            float distance = delta.magnitude;
            if (distance < .001f) continue;
            float alignment = Vector2.Dot(delta / distance, forward);
            if (alignment < 0) continue;
            float score = distance + (1f - alignment) * HomingForwardBias;
            if (score >= bestScore) continue;
            bestScore = score;
            _target = enemy.transform;
        }
    }

    void FindNearestTargetByProximity() { _target = FindNearestEnemyExcluding(); }

    Transform FindNearestEnemyExcluding()
    {
        float closestDistance = Mathf.Infinity;
        Transform closest = null;
        foreach (var enemy in EnemyBase.ActiveEnemies)
        {
            // Hit history stores EnemyBase IDs, not GameObject IDs.
            if (enemy == null || !enemy.IsAlive || _hitEnemyIDs.Contains(enemy.GetInstanceID())) continue;
            float distance = ((Vector2)enemy.transform.position - (Vector2)transform.position).sqrMagnitude;
            if (distance >= closestDistance) continue;
            closestDistance = distance;
            closest = enemy.transform;
        }
        return closest;
    }

    void SpawnEffect()
    {
        if (Stats.SuppressHitEffect) return;
        ObjectPooler.SpawnEffect(HitEffectPrefab, transform.position, Quaternion.identity);
    }

    void Deactivate()
    {
        _target = null;
        gameObject.SetActive(false);
    }

    void SilentDeactivate()
    {
        _target = null;
        gameObject.SetActive(false);
    }

    public void SetTarget(Transform t) => _target = t;

    public void SetColor(Color color)
    {
        if (_spriteRenderer != null)
        {
            _spriteRenderer.color = color;
        }
    }
}

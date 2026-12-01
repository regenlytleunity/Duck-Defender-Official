using System.Collections.Generic;
using UnityEngine;

public enum DebuffKind { Frozen, Chilled, Poison, Bleeding, Slowed, Injured, OnFire, Radiation, Stunned, Marked }

// Zones own their geometry/lifetime. Overlapping sources never multiply a debuff's potency.
public interface ICombatStatusZone
{
    bool ContainsStatusTarget(CombatStatus target);
}

[DefaultExecutionOrder(-50)]
public sealed class CombatStatus : MonoBehaviour
{
    sealed class Effect
    {
        public DebuffKind Kind;
        public float Until, LastTick, PendingDamage, PendingSeconds;
        public PlayerStats Owner;
        public EnemyBase Attacker;
        public readonly List<ICombatStatusZone> Zones = new List<ICombatStatusZone>();
        public SpriteRenderer Icon;
    }
    readonly List<Effect> _effects = new List<Effect>(10);
    readonly Stack<SpriteRenderer> _unusedIcons = new Stack<SpriteRenderer>(10);
    EnemyBase _enemy;
    PlayerHealth _player;
    Collider2D _body;
    LocalPlayer _localPlayer;
    Transform _icons;
    bool _chillOnThaw;
    static readonly Sprite[] _sprites = new Sprite[12];
    static Texture2D _sheet;
    public int Count => _effects.Count;
    public float IconTop
    {
        get
        {
            bool marked = Find(DebuffKind.Marked) != null;
            int rows = Mathf.CeilToInt((_effects.Count - (marked ? 1 : 0)) / 4f);
            return (_icons != null ? _icons.position.y : transform.position.y + 1.65f) +
                (marked ? rows * .38f + .37f : Mathf.Max(0, rows - 1) * .38f + .19f);
        }
    }
    public bool Stopped => Has(DebuffKind.Frozen) || Has(DebuffKind.Stunned);
    public float MovementMultiplier => Stopped ? 0 : Has(DebuffKind.Slowed) ? .5f : Has(DebuffKind.Chilled) ? .65f : Has(DebuffKind.Radiation) ? .75f : 1;
    public float AttackMultiplier => Stopped ? 0 : (Has(DebuffKind.Chilled) ? .65f : 1) * (Has(DebuffKind.Injured) ? .75f : 1);
    public float DamageMultiplier => Has(DebuffKind.Injured) ? .75f : 1;
    public DebuffKind KindAt(int index) => _effects[index].Kind;
    public float Remaining(DebuffKind kind) { var effect = Find(kind); return effect == null ? 0 : Mathf.Max(0, effect.Until - Time.time); }

    void Awake() { _enemy = GetComponent<EnemyBase>(); _player = GetComponent<PlayerHealth>(); _body = GetComponent<Collider2D>(); _localPlayer = GetComponent<LocalPlayer>(); }
    bool Alive => _enemy != null ? _enemy.IsAlive : _player != null && !_player.IsDead;
    Effect Find(DebuffKind kind)
    {
        for (int i = 0; i < _effects.Count; i++) if (_effects[i].Kind == kind) return _effects[i];
        return null;
    }
    public bool Has(DebuffKind kind)
    {
        var effect = Find(kind);
        return effect != null && (Time.time < effect.Until || InZone(effect));
    }
    bool InZone(Effect effect)
    {
        bool inside = false;
        for (int i = effect.Zones.Count - 1; i >= 0; i--)
        {
            var zone = effect.Zones[i];
            if (zone is Object obj && obj != null && zone.ContainsStatusTarget(this)) inside = true;
            else effect.Zones.RemoveAt(i);
        }
        return inside;
    }
    Effect Add(DebuffKind kind)
    {
        var effect = Find(kind);
        if (effect != null) return effect;
        effect = new Effect { Kind = kind, LastTick = Time.time };
        _effects.Add(effect);
        return effect;
    }
    public void Apply(DebuffKind kind, float seconds, PlayerStats owner = null, EnemyBase attacker = null)
    {
        if (!Alive || _enemy != null && !_enemy.CanTakeDamage) return;
        if (kind == DebuffKind.Bleeding || kind == DebuffKind.Marked) seconds = float.PositiveInfinity;
        if (kind == DebuffKind.Stunned)
            seconds = _player != null && attacker != null && attacker.IsElite && attacker.EnemyKind == "ground" ? 1 : 5;
        if (seconds <= 0) return;
        var effect = Add(kind);
        effect.Until = Mathf.Max(effect.Until, Time.time + seconds);
        effect.Owner = owner; effect.Attacker = attacker;
    }
    public void Expose(DebuffKind kind, ICombatStatusZone zone, PlayerStats owner)
    {
        if (!Alive || zone == null || !zone.ContainsStatusTarget(this)) return;
        var effect = Add(kind);
        if (!effect.Zones.Contains(zone)) effect.Zones.Add(zone);
        effect.Owner = owner;
    }
    public void AbsoluteZero(float seconds)
    {
        Apply(DebuffKind.Frozen, seconds);
        if (Has(DebuffKind.Frozen)) _chillOnThaw = true;
    }
    public void Remove(DebuffKind kind)
    {
        var effect = Find(kind);
        if (effect != null) Remove(effect);
    }
    void Remove(Effect effect)
    {
        if (effect.Icon != null) { effect.Icon.gameObject.SetActive(false); _unusedIcons.Push(effect.Icon); }
        _effects.Remove(effect);
    }
    public void Clear()
    {
        for (int i = _effects.Count - 1; i >= 0; i--) Remove(_effects[i]);
        _chillOnThaw = false;
    }
    void OnDisable() { Clear(); }
    void Update()
    {
        if (!Alive) { Clear(); return; }
        if (Time.timeScale == 0) return;
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            var effect = _effects[i];
            bool zone = InZone(effect);
            float end = zone ? Time.time : Mathf.Min(Time.time, effect.Until);
            float seconds = Mathf.Max(0, end - effect.LastTick);
            // A zone that ended since last Update was active until at most this frame.
            effect.LastTick = Time.time;
            float maximum = _enemy != null ? _enemy.MaxHealth : _player.MaxHealth;
            float dps = effect.Kind == DebuffKind.Poison ? 5 : effect.Kind == DebuffKind.Injured ? 1 :
                effect.Kind == DebuffKind.Bleeding || effect.Kind == DebuffKind.Radiation ? maximum * .05f :
                effect.Kind == DebuffKind.OnFire ? maximum * .1f : 0;
            effect.PendingDamage += seconds * dps;
            effect.PendingSeconds += seconds;
            bool expired = !zone && Time.time >= effect.Until;
            if (effect.PendingDamage > 0 && (effect.PendingSeconds >= 1 || expired))
            {
                float damage = effect.PendingDamage; effect.PendingDamage = effect.PendingSeconds = 0;
                if (_enemy != null) _enemy.TakeStatusDamage(damage, effect.Owner);
                else _player.TryTakeDamage(damage, true, effect.Attacker);
                if (!Alive) { Clear(); return; }
                // Rebirth/Second Wind clears statuses during damage resolution.
                if (i >= _effects.Count || _effects[i] != effect) return;
            }
            if (!expired) continue;
            bool thaw = effect.Kind == DebuffKind.Frozen && _chillOnThaw;
            Remove(effect);
            if (thaw) { _chillOnThaw = false; Apply(DebuffKind.Chilled, 5); }
        }
    }
    void LateUpdate()
    {
        if (_effects.Count == 0) return;
        if (_icons == null) { _icons = new GameObject("Debuff icons").transform; _icons.SetParent(transform, false); }
        _icons.rotation = Quaternion.identity;
        Vector3 scale = transform.lossyScale;
        _icons.localScale = new Vector3(1 / (Mathf.Abs(scale.x) < .001f ? 1 : scale.x), 1 / (Mathf.Abs(scale.y) < .001f ? 1 : scale.y), 1);
        float height = _body != null ? _body.bounds.max.y : transform.position.y + .8f;
        height = Mathf.Max(height + .3f, transform.position.y + 1.65f);
        if (_player != null && LocalCoopSession.Multiplayer && LocalCoopSession.HealthStyle == LocalCoopSession.HealthBarStyle.AbovePlayer)
            height = Mathf.Max(height, CoopRunUI.Instance != null ? CoopRunUI.Instance.StatusIconBaseline(_localPlayer != null ? _localPlayer : (_localPlayer = GetComponent<LocalPlayer>())) : transform.position.y + 2.1f);
        _icons.position = new Vector3(transform.position.x, height, transform.position.z);
        int ordinary = _effects.Count - (Find(DebuffKind.Marked) != null ? 1 : 0), index = 0;
        foreach (var effect in _effects)
        {
            if (effect.Icon == null)
            {
                effect.Icon = _unusedIcons.Count > 0 ? _unusedIcons.Pop() : new GameObject("Debuff").AddComponent<SpriteRenderer>();
                effect.Icon.transform.SetParent(_icons, false); effect.Icon.gameObject.SetActive(true);
                effect.Icon.sprite = Icon((int)effect.Kind); effect.Icon.sortingOrder = 130;
            }
            bool mark = effect.Kind == DebuffKind.Marked;
            int row = index / 4, columns = Mathf.Min(4, ordinary - row * 4);
            effect.Icon.transform.localPosition = mark ? new Vector3(0, Mathf.CeilToInt(ordinary / 4f) * .38f + .12f) :
                new Vector3((index % 4 - (columns - 1) * .5f) * .38f, row * .38f);
            effect.Icon.transform.localScale = Vector3.one * (mark ? .5f : .38f);
            if (!mark) index++;
        }
    }
    public static Sprite Icon(int index)
    {
        if (index < 0 || index >= _sprites.Length) return null;
        if (_sprites[index] != null) return _sprites[index];
        if (_sheet == null) _sheet = Resources.Load<Texture2D>("CombatIcons");
        if (_sheet == null) return null;
        float width = _sheet.width / 4f, height = _sheet.height / 3f;
        return _sprites[index] = Sprite.Create(_sheet, new Rect(index % 4 * width, _sheet.height - (index / 4 + 1) * height, width, height), Vector2.one * .5f, Mathf.Max(width, height), 0, SpriteMeshType.FullRect);
    }
}

using System.Collections.Generic;
using UnityEngine;

// A volley is independent of feather stats, piercing/ricochet cards, and the item slot after firing.
public sealed class ItemSawblade : MonoBehaviour
{
    PlayerStats _owner;
    Vector2 _direction;
    int _level, _hitsLeft, _groundMask;
    float _damage, _expires;
    bool _ricocheting;
    EnemyBase _target;
    readonly HashSet<EnemyBase> _hit = new HashSet<EnemyBase>();
    readonly RaycastHit2D[] _hits = new RaycastHit2D[64];
    Transform _art;
    const float Speed = 12, Radius = .3f;

    public static ItemSawblade Fire(PlayerStats owner, int direction, int level)
    {
        var blade = new GameObject("Sawblade volley").AddComponent<ItemSawblade>();
        blade._owner = owner; blade._level = Mathf.Clamp(level, 1, 10);
        blade._direction = direction < 0 ? Vector2.left : Vector2.right;
        blade._damage = level >= 9 ? 35 : level >= 6 ? 25 : level >= 2 ? 15 : 10;
        blade._hitsLeft = 1 + (level >= 10 ? 7 : level >= 9 ? 5 : level >= 6 ? 3 : level >= 2 ? 2 : 1);
        blade._expires = Time.time + 8;
        var movement = owner.GetComponent<PlayerController>();
        blade._groundMask = movement != null ? movement.GroundLayer.value : 0;
        Vector2 start = owner.transform.position;
        var ground = Physics2D.Raycast(start, Vector2.down, 100, blade._groundMask);
        if (ground.collider != null) start.y = ground.point.y + Radius + .02f;
        blade.transform.position = start;
        var visual = new GameObject("Blade").AddComponent<SpriteRenderer>();
        visual.transform.SetParent(blade.transform, false); visual.transform.localScale = Vector3.one * .8f;
        visual.sprite = ItemCatalog.Icon((int)ItemKind.Sawblade); visual.sortingOrder = 100;
        blade._art = visual.transform;
        return blade;
    }
    void Update()
    {
        if (Time.timeScale == 0) return;
        if (Time.time >= _expires || _owner == null) { Destroy(gameObject); return; }
        Vector2 previous = transform.position;
        if (_ricocheting)
        {
            if (_target == null || !_target.CanTakeDamage || _hit.Contains(_target)) _target = NextTarget(previous);
            if (_target != null) _direction = ((Vector2)_target.BodyCollider.bounds.center - previous).normalized;
        }
        Vector2 next = previous + _direction * Speed * Time.deltaTime;
        if (!_ricocheting)
        {
            var ground = Physics2D.Raycast(next + Vector2.up * 1.5f, Vector2.down, 4, _groundMask);
            if (ground.collider != null && ground.normal.y > .5f) next.y = ground.point.y + Radius + .02f;
            else { Destroy(gameObject); return; }
        }
        Vector2 delta = next - previous;
        int count = Physics2D.CircleCast(previous, Radius, delta.normalized, new ContactFilter2D { useTriggers = true }, _hits, delta.magnitude);
        // Physics results are not assumed sorted. Resolve closest impacts first.
        for (int pass = 0; pass < count; pass++)
        {
            int closest = -1; float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++) if (_hits[i].collider != null && _hits[i].distance < distance) { closest = i; distance = _hits[i].distance; }
            if (closest < 0) break;
            var contact = _hits[closest]; _hits[closest] = default;
            if (!_ricocheting && (_groundMask & (1 << contact.collider.gameObject.layer)) != 0 && contact.normal.y < .5f && contact.distance > .001f)
            { Destroy(gameObject); return; }
            var enemy = contact.collider.GetComponentInParent<EnemyBase>();
            if (enemy == null || !enemy.CanTakeDamage || !_hit.Add(enemy)) continue;
            enemy.TakeItemDamage(_damage * (1 + (_owner.Items != null ? _owner.Items.AdrenalineBonus : 0)) *
                (_owner.GetComponent<PlayerHealth>()?.Status?.DamageMultiplier ?? 1), _owner);
            if (enemy.IsAlive)
            {
                if (_level >= 5) enemy.LaunchAndStun();
                if (_level >= 10) enemy.ApplyBleeding(_owner);
            }
            if (--_hitsLeft <= 0) { Destroy(gameObject); return; }
            if (_level >= 10)
            {
                _target = NextTarget(contact.centroid);
                if (_target != null)
                {
                    _ricocheting = true; transform.position = contact.centroid;
                    return;
                }
            }
        }
        transform.position = next;
        _art.Rotate(0, 0, -_direction.x * 720 * Time.deltaTime);
    }
    EnemyBase NextTarget(Vector2 point)
    {
        EnemyBase nearest = null; float distance = 12 * 12;
        foreach (var enemy in EnemyBase.ActiveEnemies)
        {
            if (enemy == null || !enemy.CanTakeDamage || enemy.BodyCollider == null || _hit.Contains(enemy)) continue;
            float candidate = ((Vector2)enemy.BodyCollider.bounds.center - point).sqrMagnitude;
            if (candidate < distance) { nearest = enemy; distance = candidate; }
        }
        return nearest;
    }
}

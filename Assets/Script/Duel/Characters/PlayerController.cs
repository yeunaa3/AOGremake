using System.Collections;
using System.Collections.Generic;
using AOG.Core.Assets;
using AOG.Core.Pool;
using AOG.Core.PubSub;
using UnityEngine;
using UnityEngine.Serialization;
using ZBase.Foundation.PubSub;

namespace AOG.Duel
{
    [RequireComponent(typeof(PlayerStats))]
    [RequireComponent(typeof(Gear))]
    [RequireComponent(typeof(PlayerMove))]
    [RequireComponent(typeof(PlayerAction))]
    [RequireComponent(typeof(AutoShoot))]
    [RequireComponent(typeof(PlayerAnim))]
    public sealed class PlayerController : MonoBehaviour
    {
        [SerializeField] private int team;
        private InputSource[] inputs;
        private PlayerStats stats;
        private Gear gear;
        private PlayerMove move;
        private PlayerAction action;
        private AutoShoot autoShoot;
        private PlayerAnim anim;
        private GameManager game;
        private static readonly HashSet<Arrow> ActiveArrows = new();
        private static Arrow cachedDefaultArrowPrefab;
        private ISubscription skinChangedSub;
        private Transform arrowHoldPoint;
        private Transform arrowSpawnPoint;
        private Transform aimPoint;
        private Transform summonPoint;
        private SpriteRenderer bowVisual;
        private readonly List<SpriteRenderer> heldArrows = new List<SpriteRenderer>();
        [Header("Tên đang cầm (tạo bằng code)")]
        [FormerlySerializedAs("heldArrowScale")]
        [Tooltip("Hệ số chỉnh thêm sau khi code đã tự khớp kích thước với prefab tên bay. Để (1, 1) nếu không cần chỉnh.")]
        [SerializeField] private Vector2 heldArrowScaleMultiplier = Vector2.one;
        [SerializeField] private int heldArrowSortingOrder = 4;
        private bool playing;
        private int poweredArrowCount;
        private ArrowBuffData arrowBuff;
        private int arrowBuffSkillSlot = -1;

        [Header("Hiệu ứng khi bắn cung")]
        [Tooltip("Prefab hiệu ứng vòng tròn xuất hiện tại effect ở trong bow khi bắn.")]
        [SerializeField] private GameObject bowShotEffectPrefab;
        [Tooltip("Thời gian hiển thị của mỗi nhịp vòng tròn (giây).")]
        [SerializeField, Min(0.02f)] private float ringBeatDuration = 0.07f;
        [Header("Hiệu ứng kỹ năng High (High Beam)")]
        [Tooltip("Prefab cột ánh sáng vút thẳng lên trời từ aimtarget khi gọi trigger High.")]
        [SerializeField] private GameObject highBeamEffectPrefab;
        [Tooltip("Thời gian trễ (giây) sau khi gọi trigger High trước khi cột sáng xuất hiện. Kéo thanh trượt để chỉnh nhanh hay chậm (ví dụ 0.5s - 1.2s).")]
        [SerializeField, Range(0f, 3f)] private float highBeamDelay = 1.0f;

        /// <summary>Báo lệnh điều khiển vừa đọc được mỗi khung hình (PVP Online dùng để gửi lệnh sang máy đối thủ).</summary>
        public event System.Action<InputCmd> CommandRead;

        public int Team => team;
        public PlayerController Enemy { get; private set; }
        public PlayerStats Stats => stats;
        public PlayerMove Move => move;
        public Gear Gear => gear;
        public PlayerAction Action => action;
        public PlayerAnim Anim => anim;
        public static IEnumerable<Arrow> AllActiveArrows => ActiveArrows;
        public bool Alive => playing && stats.Alive;
        public bool CanMove => Alive && stats.CanMove;
        public bool CanAttack => Alive && stats.CanAttack;
        public bool CanSkill => Alive && stats.CanUseSkill;
        public float Face => Enemy == null ? (team == 0 ? 1f : -1f) : Mathf.Sign(Enemy.transform.position.x - transform.position.x);
        public SkillObject ActiveTauntEntity { get; set; }
        public Vector2 Aim => (ActiveTauntEntity != null && ActiveTauntEntity.gameObject.activeInHierarchy && !ActiveTauntEntity.IsDead)
            ? (Vector2)ActiveTauntEntity.transform.position
            : (aimPoint == null ? transform.position : aimPoint.position);
        public bool IsAirborne => move.IsAirborne;
        public Transform BodyEffectPoint { get; private set; }
        public Transform BowEffectPoint { get; private set; }
        public Transform ArrowSpawnPoint => arrowSpawnPoint;

        private void Awake()
        {
            inputs = GetComponents<InputSource>();
            stats = GetComponent<PlayerStats>();
            gear = GetComponent<Gear>();
            move = GetComponent<PlayerMove>();
            action = GetComponent<PlayerAction>();
            autoShoot = GetComponent<AutoShoot>();
            anim = GetComponent<PlayerAnim>();
            arrowHoldPoint = Find("arrowholdpoint");
            arrowSpawnPoint = Find("arrowspawnpoint");
            // Prefab cũ chưa tách điểm vẫn hoạt động được.
            if (arrowHoldPoint == null) arrowHoldPoint = arrowSpawnPoint;
            aimPoint = Find("aimtarget");
            summonPoint = Find("summonpoint");
            Transform bow = Find("bow");
            bowVisual = bow == null ? null : bow.GetComponent<SpriteRenderer>();
            BowEffectPoint = bow == null ? null : bow.Find("effect");
            Transform visualT = anim != null ? anim.transform : Find("Visual");
            BodyEffectPoint = visualT != null ? visualT.Find("Effect") : null;
        }

        private void OnEnable()
        {
            skinChangedSub?.Dispose();
            skinChangedSub = WorldMessenger.Subscriber.Scope<LoadoutScope>().Subscribe<SkinChangedMessage>(msg => HandleSkinChanged(msg.Skin));
        }

        private void OnDisable()
        {
            skinChangedSub?.Dispose();
            skinChangedSub = null;
        }

        private void Start()
        {
            ApplySavedSkinIfPlayer();
        }

        public void ApplySavedSkinIfPlayer()
        {
            if (team == 0 && CharacterSkinManager.Instance != null)
            {
                CharacterSkinManager.Instance.ApplyCurrentSkin(gameObject);
            }
        }

        private void HandleSkinChanged(CharacterSkinData skin)
        {
            if (team == 0 && skin != null)
            {
                CharacterSkinManager.ApplySkin(gameObject, skin);
            }
        }

        private void Update()
        {
            if (Time.timeScale <= 0f) return;

            if (!Alive || inputs == null || inputs.Length == 0)
            {
                move.Input(0f);
                anim.Values(false, stats.Stunned, stats.Frozen, stats.Burning,
                    stats.Silenced, action.ShieldOn, stats.ClipSpeed);
                return;
            }

            InputCmd cmd = default;
            foreach (InputSource source in inputs)
            {
                if (source == null || !source.isActiveAndEnabled) continue;
                InputCmd next = source.ReadCommand();
                if (Mathf.Abs(next.Move) > Mathf.Abs(cmd.Move)) cmd.Move = next.Move;
                cmd.Skill1Pressed |= next.Skill1Pressed;
                cmd.Skill2Pressed |= next.Skill2Pressed;
                cmd.Skill3Pressed |= next.Skill3Pressed;
                cmd.Skill4Pressed |= next.Skill4Pressed;
                cmd.Skill5Pressed |= next.Skill5Pressed;
            }
            CommandRead?.Invoke(cmd);
            bool usingSkill = action.State == ActionState.UsingSkill;
            // Cho phép nhận cmd.Move khi đang channeling (như Rest) để move.WantsMove kích hoạt và ngắt chiêu
            float direction = CanMove && (!usingSkill || action.IsChanneling) ? cmd.Move : 0f;
            move.Input(direction);
            if (move.Moving) action.CancelAttack();
            // Trong lúc dùng skill luôn nhìn Enemy; phím A/D không được đổi hướng.
            anim.Face(usingSkill ? Face : Mathf.Abs(direction) > 0.05f ? direction : Face);
            anim.Values(move.Moving, stats.Stunned, stats.Frozen, stats.Burning,
                stats.Silenced, action.ShieldOn, stats.ClipSpeed);

            if (!CanSkill) return;
            if (cmd.TryGetSkillSlot(out int slot)) action.Skill(slot, direction == 0f ? Face : direction);
        }

        public void LookAtEnemy()
        {
            if (anim == null) return;
            float dir = Enemy != null
                ? (Mathf.Abs(Enemy.transform.position.x - transform.position.x) > 0.001f
                    ? Mathf.Sign(Enemy.transform.position.x - transform.position.x)
                    : (team == 0 ? 1f : -1f))
                : (team == 0 ? 1f : -1f);
            if (Mathf.Abs(dir) > 0.001f)
            {
                anim.Face(dir);
            }
        }

        public void Setup(GameManager manager, PlayerController enemy, int id)
        {
            game = manager; Enemy = enemy; team = id;
            ApplySavedSkinIfPlayer();
            LookAtEnemy();
        }

        public static Arrow GetDefaultArrowPrefab()
        {
            if (cachedDefaultArrowPrefab == null)
            {
                GameObject fromResources = AssetLoader.LoadPrefab("arrow");
                if (fromResources != null) cachedDefaultArrowPrefab = fromResources.GetComponent<Arrow>();
#if UNITY_EDITOR
                if (cachedDefaultArrowPrefab == null)
                {
                    cachedDefaultArrowPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<Arrow>("Assets/Prefab/arrow.prefab");
                }
#endif
            }
            return cachedDefaultArrowPrefab;
        }

        public static void PrewarmDefaultArrow(int count = 12)
        {
            Arrow prefab = GetDefaultArrowPrefab();
            if (prefab != null && PoolManager.Instance != null)
            {
                PoolManager.Instance.Prewarm(prefab.gameObject, count);
            }
        }

        public static void ClearActiveArrows() => ActiveArrows.Clear();
        public static void UntrackActiveArrow(Arrow projectile) => ActiveArrows.Remove(projectile);

        public Arrow RentArrow(Arrow customPrefab = null)
        {
            Arrow prefab = customPrefab != null ? customPrefab : GetDefaultArrowPrefab();
            if (prefab == null || PoolManager.Instance == null) return null;

            Arrow projectile = PoolManager.Instance.Rent(prefab, Vector3.zero, Quaternion.identity, null, activate: false);
            if (projectile == null) return null;

            ActiveArrows.Add(projectile);
            projectile.PrepareForPool(ReturnArrow);
            return projectile;
        }

        private static void ReturnArrow(Arrow projectile)
        {
            if (projectile == null) return;
            ActiveArrows.Remove(projectile);
            projectile.ResetProjectile();

            if (PoolManager.HasInstance)
            {
                PoolManager.Instance.Return(projectile.gameObject);
            }
            else
            {
                Destroy(projectile.gameObject);
            }
        }

        public void RefreshInputs()
        {
            inputs = GetComponents<InputSource>();
        }

        public void ResetPlayer()
        {
            playing = false;
            StopRestHeal();
            move.Match(false);
            action.ResetAction();
            autoShoot.ResetAttack();
            stats.ResetAll();
            anim.ResetAnimation();
            StopRestHeal();
            poweredArrowCount = 0;
            ApplySavedSkinIfPlayer();
            arrowBuff = null;
            arrowBuffSkillSlot = -1;
            gear?.ResetState();
            LookAtEnemy();
        }

        public void Play(bool on)
        {
            playing = on && stats.Alive;
            move.Match(playing);
            if (playing)
            {
                LookAtEnemy();
                action.StartPassives();
            }
            if (!playing) action.Stop();
        }

        public void Shoot()
        {
            if (stats.ArrowSprite == null || Enemy == null || arrowSpawnPoint == null) return;
            bool powered = poweredArrowCount > 0;
            float damageMultiplier = powered ? arrowBuff.damageMultiplier : 1f;
            float baseSpeedMult = (stats.ArrowSpeed > 0.01f ? stats.ArrowSpeed / 9f : 1f);
            float finalSpeedMultiplier = (powered ? arrowBuff.speedMultiplier : 1f) * baseSpeedMult;
            bool fired = Fire(arrowSpawnPoint.position, Enemy.Aim, ProjectilePath.NormalArc, 0f,
                Mathf.RoundToInt(stats.Damage * damageMultiplier), stats.ArrowSprite,
                finalSpeedMultiplier,
                powered ? arrowBuff.effect : ArrowEffect.None,
                powered ? arrowBuff.effectPower : 0,
                powered ? arrowBuff.effectDuration : 0f,
                powered ? arrowBuff.lifeSteal : 0f,
                powered ? arrowBuff.worldEffectPrefab : null,
                powered && arrowBuff.resetCooldownOnHit ? arrowBuffSkillSlot : -1, isNormalShot: true);

            if (fired)
            {
                if (!powered)
                {
                    SkillAudioManager.PlayNormalArrowShoot();
                }
                else
                {
                    SkillAudioManager.PlaySkillShot(null, arrowBuff.effect);
                    poweredArrowCount--;
                    if (poweredArrowCount == 0)
                    {
                        arrowBuff = null;
                        arrowBuffSkillSlot = -1;
                    }
                }
            }
        }

        public void ApplyArrowBuff(ArrowBuffData buff, int skillSlot)
        {
            if (buff == null) return;
            arrowBuff = buff;
            arrowBuffSkillSlot = skillSlot;
            poweredArrowCount = Mathf.Max(1, buff.arrowCount);
        }

        public void StartSkillMove(float direction, float speed)
        {
            move.Lock(true);
            move.Dash(direction, speed);
            SkillAudioManager.PlayDash();
        }

        public void StartSkillJump(float direction, float horizontalSpeed, float jumpForce)
        {
            move.Lock(true);
            move.Jump(direction, horizontalSpeed, jumpForce);
            anim?.PlayJumpSmoke();
        }

        public void ShootSkill(ShotData shot, int skillSlot)
        {
            if (shot == null || Enemy == null || (shot.onlyHitAirborne && !Enemy.IsAirborne)) return;
            SkillData currentSkill = action != null ? action.CurrentSkill : null;
            SkillAudioManager.PlaySkillShot(currentSkill, shot.effect);
            int count = Mathf.Max(1, shot.count);
            int damage = Mathf.RoundToInt(stats.Damage * Mathf.Max(0f, shot.damageMultiplier));
            Sprite sprite = stats.ArrowSprite;
            float first = -(count - 1) * shot.spacing * 0.5f;

            if (shot.path == ProjectilePath.Beam)
            {
                if (Enemy.ActiveTauntEntity != null && Enemy.ActiveTauntEntity.gameObject.activeInHierarchy && !Enemy.ActiveTauntEntity.IsDead)
                {
                    Enemy.ActiveTauntEntity.TakeDamage(damage, this);
                    if (shot.resetCooldownOnHit) action.ResetSkillCooldown(skillSlot);
                    return;
                }
                int dealt = Enemy.Stats.TakeDamage(new DamageInfo(this, damage, false, Enemy.Aim,
                    shot.effect, shot.effectPower, shot.effectDuration));
                if (dealt > 0 && shot.lifeSteal > 0f) stats.Heal(Mathf.RoundToInt(dealt * shot.lifeSteal));
                if (dealt > 0 && shot.resetCooldownOnHit) action.ResetSkillCooldown(skillSlot);
                return;
            }

            for (int i = 0; i < count; i++)
            {
                float spread = first + i * shot.spacing;
                Vector2 target = Enemy.Aim;
                Vector2 start = arrowSpawnPoint != null ? arrowSpawnPoint.position : transform.position;
                if (shot.spawnNearTarget || shot.path == ProjectilePath.Falling)
                {
                    start = Enemy.Aim + new Vector2(shot.spawnOffset.x * Face, shot.spawnOffset.y);
                }
                else
                {
                    start += new Vector2(shot.spawnOffset.x * Face, shot.spawnOffset.y);
                }

                if (shot.formation == ShotFormation.Fan)
                {
                    target += Vector2.up * spread;
                }
                else if (shot.formation == ShotFormation.ParallelHorizontal)
                {
                    start += Vector2.right * spread;
                    target += Vector2.right * spread;
                }
                else
                {
                    start += Vector2.up * spread;
                    target += Vector2.up * spread;
                }

                Fire(start, target, shot.path, shot.arc, damage, sprite, shot.speedMultiplier,
                    shot.effect, shot.effectPower, shot.effectDuration, shot.lifeSteal,
                    shot.worldEffectPrefab, shot.resetCooldownOnHit ? skillSlot : -1);
            }
        }

        // Dùng cho các skill bắn một mũi tên từ cung và có hiệu ứng riêng.
        public bool ShootArrow(ProjectilePath path, float damageMultiplier, float speedMultiplier,
            ArrowEffect effect, int effectPower, float effectDuration)
        {
            if (Enemy == null || arrowSpawnPoint == null || stats.ArrowSprite == null) return false;
            return Fire(arrowSpawnPoint.position, Enemy.Aim, path, 0f,
                Mathf.RoundToInt(stats.Damage * Mathf.Max(0f, damageMultiplier)),
                stats.ArrowSprite, Mathf.Max(.01f, speedMultiplier), effect,
                effectPower, effectDuration, 0f, null, -1);
        }

        public void SpawnSkillObject(GameObject prefab, bool nearTarget, Vector2 offset, int count, float spacing)
        {
            if (prefab == null) return;
            if (prefab.GetComponent<TrapObject>() != null)
                SkillAudioManager.PlayMine();
            else if (prefab.GetComponent<SkillObject>() != null)
                SkillAudioManager.PlaySummon();
            Vector2 center = nearTarget && Enemy != null ? Enemy.transform.position : transform.position;
            center += new Vector2(offset.x * Face, offset.y);
            float first = -(Mathf.Max(1, count) - 1) * spacing * 0.5f;
            for (int i = 0; i < Mathf.Max(1, count); i++)
            {
                Vector2 position = center + Vector2.right * (first + i * spacing);
                GameObject created = PoolManager.Instance != null
                    ? PoolManager.Instance.Rent(prefab, position, Quaternion.identity)
                    : Instantiate(prefab, position, Quaternion.identity);
                SkillObject skillObject = created.GetComponent<SkillObject>();
                if (skillObject != null) skillObject.Setup(this);
            }
        }

        public void SpawnSingleVolley(SpawnData data, int skillSlot)
        {
            ExecuteSingleVolley(data, skillSlot);
        }

        private Coroutine restHealCoroutine;

        public void StartRestHeal(int healPerTick, float interval, GameObject vfxPrefab)
        {
            StopRestHeal();
            restHealCoroutine = StartCoroutine(RestHealRoutine(healPerTick, interval, vfxPrefab));
        }

        public void StopRestHeal()
        {
            if (restHealCoroutine != null)
            {
                StopCoroutine(restHealCoroutine);
                restHealCoroutine = null;
            }
        }

        private IEnumerator RestHealRoutine(int healPerTick, float interval, GameObject vfxPrefab)
        {
            float waitSec = Mathf.Max(0.1f, interval);
            while (Alive)
            {
                yield return new WaitForSeconds(waitSec);
                if (!Alive) break;
                if (healPerTick > 0) { stats.Heal(healPerTick); SkillAudioManager.PlayHeal(); }
                if (vfxPrefab != null)
                {
                    if (PoolManager.Instance != null)
                        PoolManager.Instance.Rent(vfxPrefab, transform.position, Quaternion.identity);
                    else
                        Instantiate(vfxPrefab, transform.position, Quaternion.identity);
                }
            }
            restHealCoroutine = null;
        }

        // Hệ spawn mới: prefab tự quyết định hành vi; Skill chỉ chọn điểm xuất hiện và số lượng.
        public void Spawn(SpawnData data, int skillSlot)
        {
            if (data == null || data.prefab == null || Enemy == null) return;

            if (data.volleyCount > 1)
            {
                StartCoroutine(SpawnVolleysRoutine(data, skillSlot));
            }
            else
            {
                ExecuteSingleVolley(data, skillSlot);
            }
        }

        private IEnumerator SpawnVolleysRoutine(SpawnData data, int skillSlot)
        {
            int volleys = Mathf.Max(1, data.volleyCount);
            for (int v = 0; v < volleys; v++)
            {
                if (!Alive || Enemy == null) yield break;
                ExecuteSingleVolley(data, skillSlot);
                if (v < volleys - 1 && data.volleyInterval > 0f)
                {
                    yield return new WaitForSeconds(data.volleyInterval);
                }
            }
        }

        private void ExecuteSingleVolley(SpawnData data, int skillSlot)
        {
            if (data == null || data.prefab == null || Enemy == null) return;

            Vector2 start;
            if (data.spawnPoint == SpawnPoint.AboveEnemy)
                start = Enemy.summonPoint != null ? Enemy.summonPoint.position : Enemy.transform.position + Vector3.up * 3f;
            else if (data.spawnPoint == SpawnPoint.AbovePlayer)
                start = summonPoint != null ? summonPoint.position : transform.position + Vector3.up * 3f;
            else
                start = arrowSpawnPoint != null ? arrowSpawnPoint.position : transform.position;
            start += new Vector2(data.offset.x * Face, data.offset.y);

            int count = Mathf.Max(1, data.count);
            Arrow projectilePrefab = data.prefab.GetComponent<Arrow>();
            if (projectilePrefab != null)
            {
                SkillData currentSkill = action != null ? action.CurrentSkill : null;
                ArrowEffect eff = data.hasEffect ? data.effect : ArrowEffect.None;
                SkillAudioManager.PlaySkillShot(currentSkill, eff);
                Vector2 targetSnapshot = Enemy.Aim;
                for (int i = 0; i < count; i++)
                {
                    float targetY = count == 1 ? 0f : Mathf.Lerp(-data.targetRadius, data.targetRadius, i / (count - 1f));
                    Vector2 launchPoint = start;
                    Vector2 destination = targetSnapshot + Vector2.up * targetY;
                    if (data.path == ProjectilePath.Falling)
                    {
                        float widthPerArrow = 2f * data.targetRadius / count;
                        float horizontal = -data.targetRadius + (i + .5f) * widthPerArrow;
                        if (data.randomizeRain)
                        {
                            horizontal += Random.Range(-.5f, .5f) * widthPerArrow * data.horizontalRandomness;
                            launchPoint.y += Random.Range(-data.spawnHeightVariation, data.spawnHeightVariation);
                        }
                        launchPoint.x += horizontal;
                        // Mỗi tên có một làn riêng; không chụm cả cơn mưa vào một điểm.
                        destination = targetSnapshot + Vector2.right * horizontal;
                        launchPoint.y = Mathf.Max(launchPoint.y, destination.y + .5f);
                    }
                    Arrow projectile = RentArrow(projectilePrefab);
                    if (projectile == null) continue;
                    Sprite sprite = stats.ArrowSprite;
                    projectile.Launch(this, launchPoint, destination,
                        data.path, data.arc,
                        Mathf.RoundToInt(stats.Damage * data.damageMultiplier), sprite,
                        data.speedMultiplier,
                        data.hasEffect ? data.effect : ArrowEffect.None,
                        data.effectPower, data.effectDuration,
                        shotResetCooldownSlot: -1,
                        shotGroundLifetime: data.groundDuration,
                        onHitSpawnPrefab: data.onHitPrefab,
                        customFlightAnimation: data.flightAnimationState);
                    gear?.TriggerOnShoot(projectile, false);
                }
                PlayBowShotEffect();
                return;
            }

            if (data.prefab.GetComponent<TrapObject>() != null)
            {
                SkillAudioManager.PlayMine();
            }
            else if (data.prefab.GetComponent<SkillObject>() != null)
            {
                SkillAudioManager.PlaySummon();
            }

            float first = -(count - 1) * data.objectSpacing * 0.5f;
            for (int i = 0; i < count; i++)
            {
                Vector2 position = start + Vector2.right * (first + i * data.objectSpacing);
                GameObject created = PoolManager.Instance != null
                    ? PoolManager.Instance.Rent(data.prefab, position, Quaternion.identity)
                    : Instantiate(data.prefab, position, Quaternion.identity);
                SkillObject skillObject = created.GetComponent<SkillObject>();
                if (skillObject != null) skillObject.Setup(this);

                TrapObject trapObject = created.GetComponent<TrapObject>();
                if (trapObject != null)
                {
                    trapObject.TrapCount = 1;
                    trapObject.Setup(this);
                    trapObject.transform.position = position;
                }
            }
        }

        public void ShowHeldArrows(int amount, float fanAngle)
        {
            HideHeldArrows();
            if (arrowHoldPoint == null) return;

            Sprite sprite = stats.ArrowSprite;
            if (sprite == null) return;

            int count = Mathf.Max(1, amount);
            Arrow defaultArrow = GetDefaultArrowPrefab();
            Vector3 projectileScale = defaultArrow == null ? Vector3.one : defaultArrow.transform.localScale;
            Vector3 parentScale = arrowHoldPoint.lossyScale;
            Vector3 matchingLocalScale = new Vector3(
                projectileScale.x / Mathf.Max(.0001f, Mathf.Abs(parentScale.x)),
                projectileScale.y / Mathf.Max(.0001f, Mathf.Abs(parentScale.y)),
                1f);
            while (heldArrows.Count < count)
            {
                GameObject item = new GameObject("HeldArrow_" + heldArrows.Count);
                item.transform.SetParent(arrowHoldPoint, false);
                heldArrows.Add(item.AddComponent<SpriteRenderer>());
            }

            for (int i = 0; i < count; i++)
            {
                SpriteRenderer item = heldArrows[i];
                float angle = count == 1 ? 0f : Mathf.Lerp(-fanAngle * .5f, fanAngle * .5f, i / (count - 1f));
                item.sprite = sprite;
                item.sortingLayerID = bowVisual != null ? bowVisual.sortingLayerID : 0;
                item.sortingOrder = heldArrowSortingOrder;
                item.transform.localPosition = Vector3.zero;
                item.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
                item.transform.localScale = new Vector3(
                    matchingLocalScale.x * heldArrowScaleMultiplier.x,
                    matchingLocalScale.y * heldArrowScaleMultiplier.y,
                    1f);
                item.gameObject.SetActive(true);
            }
        }

        public void HideHeldArrows()
        {
            foreach (SpriteRenderer item in heldArrows)
                if (item != null) item.gameObject.SetActive(false);
        }

        public void Hit()
        {
            SkillAudioManager.PlayPlayerHit();
            anim.Trigger("Hit");
        }

        public void Win()
        {
            playing = false;
            StopRestHeal();
            move.Match(false);
            HideHeldArrows();
            action.Stop();
            move.Lock(true);
            move.Stop();
            LookAtEnemy();
            anim.Trigger("Win");
        }

        public void Die()
        {
            playing = false;
            StopRestHeal();
            move.Match(false);
            LookAtEnemy();
            if (stats.Alive) stats.Kill();
            action.Die();
            game?.NotifyCharacterDied(this);
        }

        private bool Fire(Vector2 start, Vector2 target, ProjectilePath path, float arc,
            int damage, Sprite sprite, float speedMultiplier, ArrowEffect effect,
            int effectPower, float effectDuration, float lifeSteal,
            GameObject worldEffect, int resetCooldownSlot, bool isNormalShot = false)
        {
            Arrow arrow = RentArrow();
            if (arrow == null || sprite == null) return false;

            arrow.Launch(this, start, target, path, arc, damage, sprite, speedMultiplier,
                effect, effectPower, effectDuration, lifeSteal, worldEffect, resetCooldownSlot);
            PlayBowShotEffect();
            gear?.TriggerOnShoot(arrow, isNormalShot);
            return true;
        }

        public void FireFollowupShot(float delay)
        {
            StartCoroutine(RoutineFollowupShot(delay));
        }

        private IEnumerator RoutineFollowupShot(float delay)
        {
            yield return new WaitForSeconds(delay);
            if (!Alive || Enemy == null || arrowSpawnPoint == null || stats.ArrowSprite == null) yield break;
            Fire(arrowSpawnPoint.position, Enemy.Aim, ProjectilePath.NormalArc, 0f,
                stats.Damage, stats.ArrowSprite, 1f, ArrowEffect.None, 0, 0f, 0f, null, -1, false);
            SkillAudioManager.PlayNormalArrowShoot();
        }

        public void PlayHighBeamEffect()
        {
            StartCoroutine(PlayHighBeamRoutine(highBeamDelay));
        }

        private IEnumerator PlayHighBeamRoutine(float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (!Alive) yield break;
            Vector3 spawnPos = aimPoint != null ? aimPoint.position : (arrowSpawnPoint != null ? arrowSpawnPoint.position : transform.position);
            if (PoolManager.Instance != null)
            {
                if (highBeamEffectPrefab != null)
                    PoolManager.Instance.Rent(highBeamEffectPrefab, spawnPos, Quaternion.identity);
                else
                    PoolManager.Instance.Rent("HighBeamEffect", spawnPos, Quaternion.identity);
            }
            else if (highBeamEffectPrefab != null)
            {
                Instantiate(highBeamEffectPrefab, spawnPos, Quaternion.identity);
            }
        }

        private void PlayBowShotEffect()
        {
            if (bowShotEffectPrefab == null) return;
            Transform point = BowEffectPoint != null ? BowEffectPoint : (arrowSpawnPoint != null ? arrowSpawnPoint : transform);
            GameObject ring = PoolManager.Instance != null
                ? PoolManager.Instance.Rent(bowShotEffectPrefab, point.position, point.rotation)
                : Instantiate(bowShotEffectPrefab, point.position, point.rotation);
            if (ring != null)
            {
                StartCoroutine(AnimateBowShotRing(ring, point, ringBeatDuration));
            }
        }

        private IEnumerator AnimateBowShotRing(GameObject instance, Transform followPoint, float beatTime)
        {
            if (instance == null) yield break;

            Transform innerTransform = instance.transform.Find("InnerRing");
            Transform outerTransform = instance.transform.Find("OuterRing");
            SpriteRenderer[] renderers = instance.GetComponentsInChildren<SpriteRenderer>(true);
            int sortingOrder = (bowVisual != null ? bowVisual.sortingOrder : 10) + 2;
            int sortingLayerID = bowVisual != null ? bowVisual.sortingLayerID : 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].sortingLayerID = sortingLayerID;
                renderers[i].sortingOrder = sortingOrder + i;
            }

            // Nhịp 1: Vòng bên trong xuất hiện trước, vòng to tắt
            if (outerTransform != null) outerTransform.gameObject.SetActive(false);
            if (innerTransform != null) innerTransform.gameObject.SetActive(true);

            float elapsed = 0f;
            while (elapsed < beatTime)
            {
                if (instance == null) yield break;
                elapsed += Time.deltaTime;
                if (followPoint != null)
                {
                    instance.transform.position = followPoint.position;
                    instance.transform.rotation = followPoint.rotation;
                }
                yield return null;
            }

            // Tắt vòng bên trong
            if (innerTransform != null) innerTransform.gameObject.SetActive(false);

            // Nhịp 2: Vòng to xuất hiện rồi tắt luôn
            if (outerTransform != null) outerTransform.gameObject.SetActive(true);

            elapsed = 0f;
            while (elapsed < beatTime)
            {
                if (instance == null) yield break;
                elapsed += Time.deltaTime;
                if (followPoint != null)
                {
                    instance.transform.position = followPoint.position;
                    instance.transform.rotation = followPoint.rotation;
                }
                yield return null;
            }

            if (instance != null)
            {
                if (PoolManager.HasInstance)
                {
                    PoolManager.Instance.Return(instance);
                }
                else
                {
                    Destroy(instance);
                }
            }
        }

        private Transform Find(string name)
        {
            foreach (Transform item in GetComponentsInChildren<Transform>(true))
                if (string.Equals(item.name, name, System.StringComparison.OrdinalIgnoreCase)) return item;
            return null;
        }
    }
}

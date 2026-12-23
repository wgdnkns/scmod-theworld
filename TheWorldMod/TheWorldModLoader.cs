using System;
using System.Collections.Generic;
using Engine;
using Engine.Audio;
using Engine.Graphics;
using Game;
using GameEntitySystem;

namespace TheWorldMod
{
    /// <summary>
    /// 「替身：世界」模组（移植自 JCraft 的 The World）。
    /// Z 召唤/收回，X 连打（Muda Muda），B 回旋踢，M 蓄力冲拳，U 贯穿，N 时间停止。
    /// 模型、贴图、动作、音效全部来自 JCraft 的 the_world 资源。
    /// </summary>
    public class TheWorldModLoader : ModLoader
    {
        public const string SummonMapping = "TheWorldSummon";
        public const string BarrageMapping = "TheWorldBarrage";
        public const string KickMapping = "TheWorldKick";
        public const string ChargeMapping = "TheWorldCharge";
        public const string DonutMapping = "TheWorldDonut";
        public const string TimeStopMapping = "TheWorldTimeStop";

        const string AnimSummon = "summon";
        const string AnimIdle = "animation.theworld.idle";
        const string AnimBarrage = "animation.theworld.barrage";
        const string AnimKick = "animation.theworld.roundhouse";
        const string AnimCharge = "animation.theworld.charge";
        const string AnimChargeHit = "animation.theworld.charge_hit";
        const string AnimChargeMiss = "animation.theworld.charge_miss";
        const string AnimDonut = "animation.theworld.donut";
        const string AnimTimeStop = "animation.theworld.timestop";

        const float SummonDuration = 1.5f;
        const float DesummonFade = 0.35f;
        const float BarrageHitInterval = 0.15f;
        const float KickHitTime = 0.35f;
        const float KickLength = 1.2f;
        const float ChargeDashTime = (19f - 7f) / 20f;
        const float AssistRange = 7.5f;
        // JCraft 原版 CHARGE moveDistance=7.5；冲刺目标位置按完整视线方向推进。
        const float ChargeDashDistance = 7.5f;
        const float ChargeWindupDuration = 0.35f;
        const float ChargeHitLength = 0.7917f;
        const float ChargeMissLength = 0.7917f;
        const float DonutHitTime = 1.0f;
        const float DonutLength = 2.5f;
        const float TimeStopTriggerTime = 2.25f;
        const float TimeStopLength = 2.64f;
        const float FreezeDuration = 4.0f;
        const float FreezeRadius = 24f;

        internal const float StandChestHeight = 1.15f;   // 攻击判定起点：替身胸口高度

        // 原版 Attackment 攻击力（经护甲/韧性换算后即飘字数值）
        const float BarragePower = 3.2f;
        const float KickPower = 6.0f;
        const float ChargePower = 7.0f;
        const float DonutPower = 12.0f;

        // 原版冲量系数（ImpulseFactor 直接作为速度增量，走原生碰撞积分不会穿地）
        const float BarrageImpulse = 2.6f;
        const float KickImpulse = 8.0f;
        const float ChargeImpulse = 7.0f;
        const float DonutImpulse = 9.0f;

        const float CooldownKick = 0.5f;
        const float CooldownCharge = 1.0f;
        const float CooldownDonut = 1.2f;
        const float CooldownTimeStop = 6.0f;

        enum StandMode
        {
            None,
            Summoning,
            Idle,
            Barrage,
            Kick,
            ChargeWindup,
            ChargeDash,
            ChargeHit,
            ChargeMiss,
            Donut,
            TimeStop,
            Desummoning
        }

        sealed class FrozenEntity
        {
            public ComponentBody Body;
            public readonly List<IUpdateable> Updateables = new List<IUpdateable>();
        }

        sealed class FrozenProjectile
        {
            public Projectile Projectile;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 Rotation;
            public Vector3 AngularVelocity;
        }

        /// <summary>
        /// 「世界」的攻击：走原版 Attackment 结算管线（护甲、韧性、伤害飘字、击退、眩晕、音效全部原生），
        /// 只把冲量/眩晕/死因替换为替身招式参数。
        /// </summary>
        sealed class TheWorldAttackment : Attackment
        {
            public TheWorldAttackment(ComponentBody target, ComponentPlayer attacker, Vector3 hitPoint, Vector3 hitDirection,
                float attackPower, float impulseFactor, float stunTime, string cause)
                : base(target, attacker.Entity, hitPoint, hitDirection, attackPower)
            {
                ImpulseFactor = impulseFactor;
                StunTimeSet = stunTime;
                CauseOfDeath = cause;
                // JCraft 的 TW move 自己在命中帧播放招式音效；禁止 Attackment 再叠一层通用 Body 撞击声。
                AttackSoundName = "";
            }
        }

        static readonly Color ColorGold = new Color(255, 200, 60);
        static readonly Color ColorOrange = new Color(255, 130, 40);
        static readonly Color ColorWhiteGold = new Color(255, 235, 160);
        static readonly Color ColorPurple = new Color(170, 80, 255);
        static readonly Color ColorTimeStop = new Color(140, 200, 255);
        static readonly Color[] AuraColors = new Color[] { ColorGold, ColorOrange, ColorPurple, ColorWhiteGold };

        ComponentPlayer m_player;
        Project m_project;
        SubsystemParticles m_particles;
        SubsystemTime m_time;
        SubsystemAudio m_audio;
        SubsystemBodies m_bodies;
        SubsystemTerrain m_terrain;
        SubsystemUpdate m_updates;
        SubsystemProjectiles m_projectiles;
        TheWorldStandRenderer m_renderer;

        StandMode m_mode = StandMode.None;
        float m_modeTime;
        Vector3 m_standPos;
        Vector3 m_facing = Vector3.UnitZ;
        Vector3 m_viewForward = Vector3.UnitZ;
        Vector3 m_viewDir = Vector3.UnitZ;
        Vector3 m_cameraPos;
        Vector3 m_chargeFacing;
        float m_alpha = 1f;

        int m_animSummonId = -2;
        int m_animIdleId = -2;
        int m_animBarrageId = -2;
        int m_animKickId = -2;
        int m_animChargeId = -2;
        int m_animChargeHitId = -2;
        int m_animChargeMissId = -2;
        int m_animDonutId = -2;
        int m_animTimeStopId = -2;

        int m_barrageLoop;
        Sound m_barrageSound;
        bool m_actionHitDone;
        bool m_chargeNeedsRelease;
        double m_nextBarrageHitTime;
        double m_nextAuraTime;
        double m_cooldownKickUntil;
        double m_cooldownChargeUntil;
        double m_cooldownDonutUntil;
        double m_cooldownTimeStopUntil;
        double m_hintTime;
        bool m_hintShown;

        bool m_freezeActive;
        double m_freezeEndTime;
        readonly Dictionary<ComponentBody, FrozenEntity> m_frozenEntities = new Dictionary<ComponentBody, FrozenEntity>();
        readonly Dictionary<Projectile, FrozenProjectile> m_frozenProjectiles = new Dictionary<Projectile, FrozenProjectile>();
        float m_overlayAlpha;

        readonly List<ComponentBody> m_targets = new List<ComponentBody>();
        readonly System.Random m_random = new System.Random();

        public TheWorldModLoader()
        {
        }

        public override void __ModInitialize()
        {
            ModsManager.RegisterHook("GuiUpdate", this, 0);
            ModsManager.RegisterHook("DrawToScreen", this, 0);
            ModsManager.RegisterHook("UpdateComponentBody", this, 0);
            ModsManager.RegisterHook("OnAnimateModel", this, 0);
            ModsManager.RegisterHook("OnProjectileRaycastBody", this, 0);
            ModsManager.RegisterHook("OnComponentBodyExploded", this, 0);
            ModsManager.RegisterHook("OnComponentBodyExplodedStart", this, 0);
            Log.Information("[TheWorld] Mod initialized.");
        }

        public override IEnumerable<KeyValuePair<string, object>> GetKeyboardMappings()
        {
            yield return new KeyValuePair<string, object>(SummonMapping, Engine.Input.Key.Z);
            yield return new KeyValuePair<string, object>(BarrageMapping, Engine.Input.Key.X);
            yield return new KeyValuePair<string, object>(KickMapping, Engine.Input.Key.B);
            yield return new KeyValuePair<string, object>(ChargeMapping, Engine.Input.Key.M);
            yield return new KeyValuePair<string, object>(DonutMapping, Engine.Input.Key.U);
            yield return new KeyValuePair<string, object>(TimeStopMapping, Engine.Input.Key.N);
        }

        public override void OnProjectDisposed()
        {
            try
            {
                ResetState();
            }
            catch (Exception e)
            {
                Log.Error("[TheWorld] " + e);
            }
        }

        public override void GuiUpdate(ComponentGui componentGui)
        {
            try
            {
                Update(componentGui);
            }
            catch (Exception e)
            {
                Log.Error("[TheWorld] " + e);
            }
        }

        public override void DrawToScreen(ViewWidget viewWidget, Widget.DrawContext dc)
        {
            try
            {
                DrawOverlay(viewWidget, dc);
            }
            catch (Exception e)
            {
                Log.Error("[TheWorld] " + e);
            }
        }

        /// <summary>时间停止期间：跳过被冻结实体的原生物理积分（位移/重力/碰撞/旋转都不再推进）。</summary>
        public override void UpdateComponentBody(ComponentBody componentBody, float dt, bool skippedByOtherMods, out bool skipVanilla)
        {
            skipVanilla = m_freezeActive && componentBody != null && m_frozenEntities.ContainsKey(componentBody);
        }

        /// <summary>时间停止期间：冻结实体的模型动画停在最后一帧姿态，不再播放。</summary>
        public override void OnAnimateModel(ComponentModel componentModel, out bool skip)
        {
            skip = false;
            if (!m_freezeActive || componentModel == null)
            {
                return;
            }
            Entity entity = componentModel.Entity;
            if (entity == null)
            {
                return;
            }
            ComponentBody body = entity.FindComponent<ComponentBody>();
            if (body != null && m_frozenEntities.ContainsKey(body))
            {
                skip = true;
            }
        }

        /// <summary>时间停止期间：敌方投射物冻结，且不判定命中被冻结的目标。</summary>
        public override void OnProjectileRaycastBody(ComponentBody componentBody, Projectile projectile, float distance, out bool ignore)
        {
            ignore = false;
            if (!m_freezeActive || componentBody == null || projectile == null || !m_frozenEntities.ContainsKey(componentBody))
            {
                return;
            }
            if (m_player == null || projectile.OwnerEntity != m_player.Entity)
            {
                ignore = true;
            }
        }

        /// <summary>时间停止期间：爆炸不得让被冻结实体产生震动。</summary>
        public override void OnComponentBodyExplodedStart(ComponentBody componentBody, Vector3 explosionCenter, float explosionPressure, ref float strength)
        {
            if (m_freezeActive && componentBody != null && m_frozenEntities.ContainsKey(componentBody))
            {
                strength = 0f;
            }
        }

        /// <summary>时间停止期间：爆炸不得对被冻结实体造成伤害、击退或点燃。</summary>
        public override void OnComponentBodyExploded(ComponentBody componentBody, ref Injury explosionInjury, ref Vector3 impulse, ref bool setOnFire, ref float fluctuation)
        {
            if (m_freezeActive && componentBody != null && m_frozenEntities.ContainsKey(componentBody))
            {
                impulse = Vector3.Zero;
                setOnFire = false;
                fluctuation = 0f;
                if (explosionInjury != null)
                {
                    explosionInjury.Amount = 0f;
                }
            }
        }

        static Engine.Input.Key GetKey(string mapping, Engine.Input.Key fallback)
        {
            object value = SettingsManager.GetKeyboardMapping(mapping, false);
            if (value is Engine.Input.Key key)
            {
                return key;
            }
            return fallback;
        }

        static bool IsKeyDown(string mapping, Engine.Input.Key fallback)
        {
            return Engine.Input.Keyboard.IsKeyDown(GetKey(mapping, fallback));
        }

        static bool IsKeyDownOnce(string mapping, Engine.Input.Key fallback)
        {
            return Engine.Input.Keyboard.IsKeyDownOnce(GetKey(mapping, fallback));
        }

        int GetAnim(ref int cache, string name)
        {
            if (cache == -2)
            {
                cache = TheWorldModel.FindAnimation(name);
                if (cache < 0)
                {
                    Log.Error("[TheWorld] Animation not found: " + name);
                }
            }
            return cache;
        }

        void ResetState()
        {
            StopBarrageSound();
            // 先恢复被时间停止移除的更新项与投射物速度，再清空引用，避免留下永久冻结的实体。
            try
            {
                UnfreezeAll();
            }
            catch (Exception e)
            {
                Log.Error("[TheWorld] Unfreeze error: " + e);
            }
            if (m_particles != null && m_renderer != null)
            {
                try
                {
                    m_particles.RemoveParticleSystem(m_renderer, false);
                }
                catch (Exception)
                {
                }
            }
            m_renderer = null;
            m_particles = null;
            m_time = null;
            m_audio = null;
            m_bodies = null;
            m_terrain = null;
            m_updates = null;
            m_projectiles = null;
            m_project = null;
            m_player = null;
            m_mode = StandMode.None;
            m_modeTime = 0f;
            m_alpha = 1f;
            m_freezeActive = false;
            m_frozenEntities.Clear();
            m_frozenProjectiles.Clear();
            m_overlayAlpha = 0f;
            m_targets.Clear();
        }

        void BindPlayer(ComponentPlayer player)
        {
            ResetState();
            m_player = player;
            m_project = player.Project;
            if (m_project == null)
            {
                return;
            }
            m_particles = m_project.FindSubsystem<SubsystemParticles>(true);
            m_time = m_project.FindSubsystem<SubsystemTime>(true);
            m_audio = m_project.FindSubsystem<SubsystemAudio>(true);
            m_bodies = m_project.FindSubsystem<SubsystemBodies>(true);
            m_terrain = m_project.FindSubsystem<SubsystemTerrain>(true);
            m_updates = m_project.FindSubsystem<SubsystemUpdate>(true);
            m_projectiles = m_project.FindSubsystem<SubsystemProjectiles>(true);
            if (m_particles != null)
            {
                m_renderer = new TheWorldStandRenderer();
                m_particles.AddParticleSystem(m_renderer, false);
            }
            Log.Information("[TheWorld] Bound player, renderer=" + (m_renderer != null) + ", audio=" + (m_audio != null));
        }

        void Update(ComponentGui gui)
        {
            ComponentPlayer player = gui.Entity.FindComponent<ComponentPlayer>();
            if (player == null || player.ComponentBody == null)
            {
                return;
            }
            if (player != m_player)
            {
                BindPlayer(player);
            }
            if (m_renderer == null || m_time == null || m_project == null)
            {
                return;
            }
            if (m_time.GameTimeFactor <= 0f || gui.ModalPanelWidget != null || player.ComponentHealth.Health <= 0f)
            {
                if (m_mode == StandMode.Barrage)
                    EnterMode(StandMode.Idle, m_time.GameTime);
                if (m_time.GameTimeFactor <= 0f) return;
            }
            float dt = MathUtils.Clamp(m_time.GameTimeDelta, 0f, 0.1f);
            double now = m_time.GameTime;

            UpdateFacing(player);

            if (m_hintTime > 0.0 && now >= m_hintTime)
            {
                m_hintTime = 0.0;
                gui.DisplaySmallMessage("Z收回 X连打 B踢击 M蓄力 U贯穿 N时停", new Color(255, 230, 160), false, false);
            }

            if (gui.ModalPanelWidget == null && player.ComponentHealth.Health > 0f)
                ProcessInput(gui, player, now);
            UpdateState(gui, player, now, dt);
            UpdateTimeStop(now, dt);
            UpdateOverlay(dt);
        }

        void UpdateFacing(ComponentPlayer player)
        {
            Camera camera = player.GameWidget != null ? player.GameWidget.ActiveCamera : null;
            if (camera == null)
            {
                return;
            }
            // Camera.ViewDirection 按引擎约定是从相机位置指向观察目标的射线方向。
            m_cameraPos = camera.ViewPosition;
            Vector3 view = camera.ViewDirection;
            Vector3 flat = new Vector3(view.X, 0f, view.Z);
            if (flat.LengthSquared() > 1e-4f)
            {
                m_viewForward = Vector3.Normalize(flat);
            }
            if (view.LengthSquared() > 1e-6f)
            {
                m_viewDir = Vector3.Normalize(view);
            }
        }

        /// <summary>替身出招起点：替身胸口（玩家脚下 + 替身高度）。</summary>
        Vector3 StrikeOrigin()
        {
            return m_standPos + Vector3.UnitY * StandChestHeight;
        }

        /// <summary>三维瞄准方向：优先玩家相机真实朝向（含俯仰），退化时用替身水平朝向。</summary>
        Vector3 AimDirection(Vector3 fallbackFlat)
        {
            Vector3 aim = m_viewDir;
            if (aim.LengthSquared() > 1e-6f)
            {
                return aim;
            }
            return fallbackFlat;
        }

        void ProcessInput(ComponentGui gui, ComponentPlayer player, double now)
        {
            bool summonDown = IsKeyDownOnce(SummonMapping, Engine.Input.Key.Z);
            bool barrageHeld = IsKeyDown(BarrageMapping, Engine.Input.Key.X);
            bool kickDown = IsKeyDownOnce(KickMapping, Engine.Input.Key.B);
            bool chargeHeld = IsKeyDown(ChargeMapping, Engine.Input.Key.M);
            if (!chargeHeld)
            {
                m_chargeNeedsRelease = false;
            }
            bool donutDown = IsKeyDownOnce(DonutMapping, Engine.Input.Key.U);
            bool timeStopDown = IsKeyDownOnce(TimeStopMapping, Engine.Input.Key.N);

            if (summonDown)
            {
                if (m_mode == StandMode.None)
                {
                    Summon(gui, player, now);
                    return;
                }
                if (m_mode == StandMode.Idle || m_mode == StandMode.Barrage)
                {
                    StopBarrageSound();
                    Desummon();
                    return;
                }
            }

            bool canAct = m_mode == StandMode.Idle || m_mode == StandMode.Barrage;
            if (!canAct)
            {
                return;
            }
            if (barrageHeld)
            {
                if (m_mode != StandMode.Barrage)
                {
                    EnterMode(StandMode.Barrage, now);
                }
            }
            else if (m_mode == StandMode.Barrage)
            {
                StopBarrageSound();
                m_mode = StandMode.Idle;
                m_modeTime = 0f;
            }

            if (kickDown && now >= m_cooldownKickUntil)
            {
                m_cooldownKickUntil = now + CooldownKick;
                EnterMode(StandMode.Kick, now);
                PlaySound("Audio/kick", 1f, 1f, SoundPos());
            }
            else if (IsKeyDownOnce(ChargeMapping, Engine.Input.Key.M) && !m_chargeNeedsRelease && now >= m_cooldownChargeUntil)
            {
                m_chargeNeedsRelease = true;
                m_cooldownChargeUntil = now + CooldownCharge;
                EnterMode(StandMode.ChargeWindup, now);
                PlaySound("Audio/charge", 1f, 1f, SoundPos());
            }
            else if (donutDown && now >= m_cooldownDonutUntil)
            {
                m_cooldownDonutUntil = now + CooldownDonut;
                EnterMode(StandMode.Donut, now);
                PlaySound("Audio/donut", 1f, 1f, SoundPos());
            }
            else if (timeStopDown && now >= m_cooldownTimeStopUntil)
            {
                m_cooldownTimeStopUntil = now + CooldownTimeStop;
                EnterMode(StandMode.TimeStop, now);
                PlaySound("Audio/time_stop", 1f, 1f, SoundPos());
            }
        }

        void EnterMode(StandMode mode, double now)
        {
            if (mode != StandMode.Barrage)
            {
                StopBarrageSound();
            }
            m_mode = mode;
            m_modeTime = 0f;
            m_actionHitDone = false;
            if (mode == StandMode.Barrage)
            {
                m_barrageLoop = -1;
                m_nextBarrageHitTime = now;
            }
            else if (mode == StandMode.Kick)
            {
                m_actionHitDone = false;
            }
            else if (mode == StandMode.Donut)
            {
                m_actionHitDone = false;
            }
            else if (mode == StandMode.TimeStop)
            {
                m_actionHitDone = false;
            }
        }

        void Summon(ComponentGui gui, ComponentPlayer player, double now)
        {
            Vector3 f = m_viewForward;
            m_standPos = player.ComponentBody.Position + f * 1.45f;
            // 渲染器与攻击都把 Forward 定义为“相机水平朝向”；召唤阶段不能使用反向向量，
            // 否则替身出现时会先背对玩家，随后在待机状态突然转身。
            m_facing = f;
            m_alpha = 1f;
            m_mode = StandMode.Summoning;
            m_modeTime = 0f;
            m_actionHitDone = false;
            m_nextAuraTime = now + 0.1;
            if (m_renderer != null)
            {
                m_renderer.Visible = true;
                m_renderer.Position = m_standPos;
                m_renderer.Forward = m_facing;
                m_renderer.Animation = GetAnim(ref m_animSummonId, AnimSummon);
                m_renderer.AnimationTime = 0f;
                m_renderer.Alpha = 1f;
            }
            PlaySound("Audio/summon", 1f, 1f, SoundPos());
            SpawnBurst(m_standPos + Vector3.UnitY * 1.1f, ColorPurple, FireworksBlock.Shape.LargeBurst, 0.12f);
            SpawnBurst(m_standPos + Vector3.UnitY * 1.1f, ColorGold, FireworksBlock.Shape.SmallBurst, 0.1f);
            gui.DisplaySmallMessage("替身「世界」！", new Color(255, 200, 80), true, true);
            if (!m_hintShown)
            {
                m_hintShown = true;
                m_hintTime = now + 1.7;
            }
        }

        void Desummon()
        {
            m_mode = StandMode.Desummoning;
            m_modeTime = 0f;
            m_alpha = 1f;
            PlaySound("Audio/desummon", 1f, 1f, SoundPos());
        }

        void UpdateState(ComponentGui gui, ComponentPlayer player, double now, float dt)
        {
            if (m_mode == StandMode.None)
            {
                if (m_renderer != null)
                {
                    m_renderer.Visible = false;
                }
                return;
            }
            // 按键被释放后这一帧会先离开 Barrage 分支，确保绑定的攻击音效能立即停止；
            // 该调用也兜住切换到其它招式、结束招式的所有路径。
            if (m_mode != StandMode.Barrage)
            {
                StopBarrageSound();
            }

            Vector3 playerPos = player.ComponentBody.Position;
            Vector3 f = m_viewForward;
            Vector3 right = Vector3.Cross(f, Vector3.UnitY);
            if (right.LengthSquared() > 1e-6f)
            {
                right = Vector3.Normalize(right);
            }
            else
            {
                right = Vector3.UnitX;
            }

            m_modeTime += dt;

            Vector3 targetPos = m_standPos;
            Vector3 targetFacing = f;
            float moveSpeed = 14f;
            int anim = GetAnim(ref m_animIdleId, AnimIdle);
            float animTime = m_modeTime;
            float alpha = 1f;
            bool visible = true;

            switch (m_mode)
            {
                case StandMode.Summoning:
                    targetPos = playerPos + f * 1.45f;
                    targetFacing = f;
                    moveSpeed = 100f;
                    anim = GetAnim(ref m_animSummonId, AnimSummon);
                    animTime = m_modeTime;
                    if (m_modeTime >= SummonDuration)
                    {
                        m_mode = StandMode.Idle;
                        m_modeTime = 0f;
                    }
                    break;

                case StandMode.Idle:
                    targetPos = playerPos - f * 1.15f - right * 0.55f;
                    targetFacing = f;
                    moveSpeed = 10f;
                    anim = GetAnim(ref m_animIdleId, AnimIdle);
                    animTime = m_modeTime;
                    if (now >= m_nextAuraTime)
                    {
                        m_nextAuraTime = now + 0.22;
                        SpawnAura();
                    }
                    break;

                case StandMode.Barrage:
                    ApproachTarget(playerPos, dt);
                    targetFacing = m_viewDir;
                    moveSpeed = 0f;
                    anim = GetAnim(ref m_animBarrageId, AnimBarrage);
                    animTime = m_modeTime;
                    if (m_barrageLoop < 0)
                    {
                        m_barrageLoop = 0;
                        // 原版 TW_BARRAGE 在招式启动时绑定播放，不按动画循环重播。
                        StopBarrageSound();
                        m_barrageSound = PlaySound("Audio/barrage", 1f, 1f, SoundPos(), true);
                    }
                    if (now >= m_nextBarrageHitTime)
                    {
                        m_nextBarrageHitTime = now + BarrageHitInterval;
                        BarrageStrike(player, f);
                    }
                    break;

                case StandMode.Kick:
                    if (!m_actionHitDone) ApproachTarget(playerPos, dt);
                    targetFacing = m_viewDir;
                    moveSpeed = 0f;
                    anim = GetAnim(ref m_animKickId, AnimKick);
                    animTime = m_modeTime;
                    if (!m_actionHitDone && m_modeTime >= KickHitTime)
                    {
                        m_actionHitDone = true;
                        KickStrike(player, f);
                    }
                    if (m_modeTime >= KickLength)
                    {
                        m_mode = StandMode.Idle;
                        m_modeTime = 0f;
                    }
                    break;

                case StandMode.ChargeWindup:
                    targetPos = playerPos;
                    targetFacing = m_viewDir;
                    moveSpeed = 20f;
                    anim = GetAnim(ref m_animChargeId, AnimCharge);
                    if (m_modeTime >= ChargeWindupDuration)
                    {
                        m_mode = StandMode.ChargeDash;
                        m_modeTime -= ChargeWindupDuration;
                        goto case StandMode.ChargeDash;
                    }
                    break;

                case StandMode.ChargeDash:
                {
                    targetFacing = m_viewDir;
                    moveSpeed = 0f;
                    anim = GetAnim(ref m_animChargeId, AnimCharge);
                    animTime = ChargeWindupDuration + m_modeTime;
                    float stepTime = MathUtils.Min(dt, m_modeTime) - MathUtils.Max(0f, m_modeTime - ChargeDashTime);
                    Vector3 end = m_standPos + m_viewDir * (ChargeDashDistance * stepTime / ChargeDashTime);
                    Vector3 clipped = ClipMotion(m_standPos, end);
                    bool blocked = Vector3.Distance(clipped, end) > 0.001f;
                    bool hit = ChargeStrike(player, m_viewDir);
                    if (!hit)
                    {
                        m_standPos = clipped;
                        hit = ChargeStrike(player, m_viewDir);
                    }
                    if (hit || blocked || m_modeTime >= ChargeDashTime)
                    {
                        m_chargeFacing = m_viewDir;
                        if (hit)
                        {
                            m_mode = StandMode.ChargeHit;
                            m_modeTime = 0f;
                            anim = GetAnim(ref m_animChargeHitId, AnimChargeHit);
                            animTime = 0f;
                        }
                        else
                        {
                            m_mode = StandMode.ChargeMiss;
                            m_modeTime = 0f;
                            anim = GetAnim(ref m_animChargeMissId, AnimChargeMiss);
                            animTime = 0f;
                        }
                    }
                    break;
                }

                case StandMode.ChargeHit:
                    targetPos = m_standPos;
                    targetFacing = m_chargeFacing;
                    moveSpeed = 0f;
                    anim = GetAnim(ref m_animChargeHitId, AnimChargeHit);
                    animTime = m_modeTime;
                    if (m_modeTime >= ChargeHitLength)
                    {
                        m_mode = StandMode.Idle;
                        m_modeTime = 0f;
                    }
                    break;

                case StandMode.ChargeMiss:
                    targetPos = m_standPos;
                    targetFacing = m_chargeFacing;
                    moveSpeed = 10f;
                    anim = GetAnim(ref m_animChargeMissId, AnimChargeMiss);
                    animTime = m_modeTime;
                    if (m_modeTime >= ChargeMissLength)
                    {
                        m_mode = StandMode.Idle;
                        m_modeTime = 0f;
                    }
                    break;

                case StandMode.Donut:
                    if (!m_actionHitDone) ApproachTarget(playerPos, dt);
                    targetFacing = m_viewDir;
                    moveSpeed = 0f;
                    anim = GetAnim(ref m_animDonutId, AnimDonut);
                    animTime = m_modeTime;
                    if (!m_actionHitDone && m_modeTime >= DonutHitTime)
                    {
                        m_actionHitDone = true;
                        DonutStrike(player, f);
                    }
                    if (m_modeTime >= DonutLength)
                    {
                        m_mode = StandMode.Idle;
                        m_modeTime = 0f;
                    }
                    break;

                case StandMode.TimeStop:
                    targetPos = playerPos + f * 1.2f;
                    targetFacing = f;
                    moveSpeed = 24f;
                    anim = GetAnim(ref m_animTimeStopId, AnimTimeStop);
                    animTime = m_modeTime;
                    if (!m_actionHitDone && m_modeTime >= TimeStopTriggerTime)
                    {
                        m_actionHitDone = true;
                        TriggerTimeStop(gui, player, now);
                    }
                    if (m_modeTime >= TimeStopLength)
                    {
                        m_mode = StandMode.Idle;
                        m_modeTime = 0f;
                    }
                    break;

                case StandMode.Desummoning:
                    targetPos = m_standPos;
                    targetFacing = m_facing;
                    moveSpeed = 0f;
                    anim = GetAnim(ref m_animIdleId, AnimIdle);
                    animTime = m_modeTime;
                    alpha = MathUtils.Clamp(1f - m_modeTime / DesummonFade, 0f, 1f);
                    if (m_modeTime >= DesummonFade)
                    {
                        m_mode = StandMode.None;
                        visible = false;
                    }
                    break;
            }

            if (moveSpeed >= 90f)
            {
                m_standPos = targetPos;
            }
            else if (moveSpeed > 0f)
            {
                float k = 1f - (float)Math.Exp(-dt * moveSpeed);
                m_standPos += (targetPos - m_standPos) * k;
            }

            m_facing = targetFacing;

            m_alpha = alpha;
            if (m_renderer != null)
            {
                m_renderer.Position = m_standPos;
                m_renderer.Forward = m_facing;
                m_renderer.Animation = anim;
                m_renderer.AnimationTime = animTime;
                m_renderer.Alpha = alpha;
                m_renderer.Visible = visible;
            }
        }

        Vector3 SoundPos()
        {
            return m_standPos + Vector3.UnitY * 1.2f;
        }

        void PlaySound(string name, float volume, float pitch, Vector3 position)
        {
            if (m_audio == null)
            {
                return;
            }
            try
            {
                float distance = m_audio.CalculateListenerDistance(position);
                float attenuatedVolume = m_audio.CalculateVolume(distance, 3f) * volume;
                if (attenuatedVolume <= AudioManager.MinAudibleVolume)
                {
                    return;
                }
                Sound sound = new Sound(ContentManager.Get<SoundBuffer>(name), attenuatedVolume,
                    pitch, 0f, false, true);
                sound.Play(position);
            }
            catch (Exception e)
            {
                Log.Error("[TheWorld] Sound failed: " + name + " " + e.Message);
            }
        }

        Sound PlaySound(string name, float volume, float pitch, Vector3 position, bool looped)
        {
            if (m_audio == null || m_project == null)
            {
                return null;
            }
            try
            {
                float distance = m_audio.CalculateListenerDistance(position);
                float attenuatedVolume = m_audio.CalculateVolume(distance, 3f) * volume;
                if (attenuatedVolume <= AudioManager.MinAudibleVolume)
                {
                    return null;
                }
                Sound sound = new Sound(ContentManager.Get<SoundBuffer>(name), attenuatedVolume, pitch, 0f, looped, true);
                sound.Play(position);
                return sound;
            }
            catch (Exception e)
            {
                Log.Error("[TheWorld] Sound failed: " + name + " " + e.Message);
                return null;
            }
        }

        void StopBarrageSound()
        {
            if (m_barrageSound != null)
            {
                try
                {
                    m_barrageSound.Stop();
                    m_barrageSound.Dispose();
                }
                catch (Exception)
                {
                }
                m_barrageSound = null;
            }
        }

        void SpawnBurst(Vector3 pos, Color color, FireworksBlock.Shape shape, float size)
        {
            if (m_particles == null)
            {
                return;
            }
            m_particles.AddParticleSystem(new FireworksParticleSystem(pos, color, shape, 1f, size), false);
        }

        void SpawnAura()
        {
            if (m_particles == null)
            {
                return;
            }
            float rx = (float)(m_random.NextDouble() - 0.5) * 1.1f;
            float ry = 0.4f + (float)m_random.NextDouble() * 1.5f;
            float rz = (float)(m_random.NextDouble() - 0.5) * 0.9f;
            Vector3 p = m_standPos + new Vector3(rx, ry, rz);
            Color c = AuraColors[m_random.Next(AuraColors.Length)];
            m_particles.AddParticleSystem(new FireworksParticleSystem(p, c, FireworksBlock.Shape.SmallBurst, 1f, 0.055f), false);
        }

        /// <summary>
        /// 三维寻敌：以替身胸口为起点、玩家真实视线方向为轴，对目标包围盒做球体近似锥判定；
        /// 不再用“玩家脚下 ±2.2/2.6”的竖直硬门槛，所以站在高处/平台/飞行/位于下方的目标都能被打中。
        /// 同时逐目标做地形视线遮挡检测：隔墙、隔着地板的目标不会被击中（攻击不再穿地）。
        /// </summary>
        void FindTargets(Vector3 origin, Vector3 aim, float range, float cosHalfAngle, bool closestOnly)
        {
            m_targets.Clear();
            if (m_bodies == null)
            {
                return;
            }
            Vector3 aimDir = aim.LengthSquared() > 1e-6f ? Vector3.Normalize(aim) : m_facing;
            float halfAngle = MathF.Acos(MathUtils.Clamp(cosHalfAngle, -1f, 1f));
            ComponentBody best = null;
            float bestDist = float.MaxValue;
            foreach (ComponentBody body in m_bodies.Bodies)
            {
                if (body == null || body.Entity == null)
                {
                    continue;
                }
                if (m_player != null && body.Entity == m_player.Entity)
                {
                    continue;
                }
                ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
                if (health == null || health.Health <= 0f)
                {
                    continue;
                }
                BoundingBox box = body.BoundingBox;
                Vector3 center = (box.Min + box.Max) * 0.5f;
                Vector3 to = center - origin;
                float dist = to.Length();
                float radius = 0.5f * Vector3.Distance(box.Min, box.Max);
                if (dist > range + radius)
                {
                    continue;
                }
                // 用包围盒上离攻击起点最近的点做方向与距离，而不是只看中心。
                // 这样近身的大型目标不会被中心点把有效攻击距离“吃掉”，抬高/低处目标也按真实视线判断。
                Vector3 nearest = new Vector3(
                    MathUtils.Clamp(origin.X, box.Min.X, box.Max.X),
                    MathUtils.Clamp(origin.Y, box.Min.Y, box.Max.Y),
                    MathUtils.Clamp(origin.Z, box.Min.Z, box.Max.Z));
                Vector3 toNearest = nearest - origin;
                float nearestDist = toNearest.Length();
                Vector3 dir = dist > 1e-4f ? to * (1f / dist) : aimDir;
                if (nearestDist > 1e-4f)
                {
                    dir = toNearest * (1f / nearestDist);
                }
                float effectiveDist = nearestDist > 1e-4f ? nearestDist : dist;
                if (effectiveDist > range)
                {
                    continue;
                }
                float cos = Vector3.Dot(aimDir, dir);
                float angle = MathF.Acos(MathUtils.Clamp(cos, -1f, 1f));
                // 目标体积带来的角半径（近大远小），保证贴身目标与大体型目标不会因中心角偏差被漏掉
                float angularRadius = MathF.Atan2(radius, MathF.Max(dist, 1e-3f));
                if (effectiveDist > 0.45f && angle > halfAngle + angularRadius)
                {
                    continue;
                }
                Vector3 playerChest = m_player.ComponentBody.Position + Vector3.UnitY * StandChestHeight;
                if (!HasTerrainLineOfSight(origin, box) || !HasTerrainLineOfSight(playerChest, box))
                {
                    continue;
                }
                if (closestOnly)
                {
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        best = body;
                    }
                }
                else
                {
                    m_targets.Add(body);
                }
            }
            if (closestOnly && best != null)
            {
                m_targets.Add(best);
            }
        }

        /// <summary>
        /// 判断从 origin 到目标身体「最近面」之间是否存在地形遮挡。
        /// 用射线与目标包围盒求最近交点，只对「起点 → 最近面」这一段做地形射线检测：
        /// 隔地面/墙体会因地形命中在最近面之前而被挡下；贴身目标或露在遮挡物上方的目标
        /// 最近面处没有地形遮挡，仍可正常命中，不会被误挡。
        /// </summary>
        bool HasTerrainLineOfSight(Vector3 origin, BoundingBox box)
        {
            if (m_terrain == null)
            {
                return true;
            }
            Vector3 to = (box.Min + box.Max) * 0.5f - origin;
            float len = to.Length();
            if (len < 1e-4f)
            {
                return true;
            }
            Vector3 dir = to * (1f / len);
            Ray3 ray = new Ray3(origin, dir);
            float? near = ray.Intersection(box);
            float dist = near.HasValue ? near.Value : len;
            if (dist <= 0f)
            {
                return true;
            }
            TerrainRaycastResult? hit = m_terrain.Raycast(origin, origin + dir * MathUtils.Min(dist, len), false, true, null);
            return !hit.HasValue || hit.Value.Distance >= dist - 0.06f;
        }

        static Vector3 BodyCenter(ComponentBody body)
        {
            BoundingBox box = body.BoundingBox;
            return (box.Min + box.Max) * 0.5f;
        }

        /// <summary>
        /// 统一的命中结算：交给原版 Attackment 管线（护甲、韧性、真实伤害飘字、击退、眩晕、受击音效），
        /// 不再直接 Injure、不再伪造“最低 1 点伤害”的飘字，也不再用裸 ApplyImpulse 把实体打飞。
        /// </summary>
        void HitBody(ComponentBody body, ComponentPlayer player, float power, float impulseFactor, float stunTime, string cause, Color sparkColor, string hitSound = "")
        {
            if (body == null || body.Entity == null)
            {
                return;
            }
            ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
            if (health == null || health.Health <= 0f)
            {
                return;
            }
            Vector3 origin = StrikeOrigin();
            Vector3 hitPos = BodyCenter(body);
            Vector3 hitDir = hitPos - origin;
            if (hitDir.LengthSquared() > 1e-6f)
            {
                hitDir = Vector3.Normalize(hitDir);
            }
            else
            {
                hitDir = m_facing;
            }
            TheWorldAttackment attackment = new TheWorldAttackment(body, player, hitPos, hitDir, power, impulseFactor, stunTime, cause);
            // 目标音效在原版招式命中时另播；Attackment 的随机 Body 音效关闭以免叠加。
            attackment.AttackSoundName = "";
            ComponentMiner.AttackBody(attackment);
            if (hitSound.Length > 0)
            {
                PlaySound(hitSound, 1f, 1f, body.Position);
            }
            Vector3 fxPos = body.Position + new Vector3(0f, 0.9f, 0f);
            SpawnBurst(fxPos, sparkColor, FireworksBlock.Shape.SmallBurst, 0.08f);
        }

        void BarrageStrike(ComponentPlayer player, Vector3 f)
        {
            Vector3 origin = StrikeOrigin();
            Vector3 aim = AimDirection(f);
            FindTargets(origin, aim, 1.5f, 0.7f, false);
            for (int i = 0; i < m_targets.Count; i++)
            {
                ComponentBody body = m_targets[i];
                HitBody(body, player, BarragePower, BarrageImpulse, 0.15f, "TheWorldBarrage", ColorGold);
            }
        }

        void KickStrike(ComponentPlayer player, Vector3 f)
        {
            Vector3 origin = StrikeOrigin();
            Vector3 aim = AimDirection(f);
            FindTargets(origin, aim, 1.8f, 0.5f, false);
            if (m_targets.Count > 0)
            {
                SpawnBurst(BodyCenter(m_targets[0]), ColorWhiteGold, FireworksBlock.Shape.LargeBurst, 0.1f);
            }
            for (int i = 0; i < m_targets.Count; i++)
            {
                HitBody(m_targets[i], player, KickPower, KickImpulse, 0.6f, "TheWorldKick", ColorGold, "Audio/kick_hit");
            }
        }

        bool ChargeStrike(ComponentPlayer player, Vector3 f)
        {
            Vector3 origin = StrikeOrigin();
            Vector3 aim = AimDirection(f);
            FindTargets(origin, aim, 1.5f, 0.85f, true);
            if (m_targets.Count == 0)
            {
                return false;
            }
            SpawnBurst(m_standPos + f * 0.8f + Vector3.UnitY * 1.1f, ColorOrange, FireworksBlock.Shape.LargeBurst, 0.12f);
            for (int i = 0; i < m_targets.Count; i++)
            {
                HitBody(m_targets[i], player, ChargePower, ChargeImpulse, 0.5f, "TheWorldCharge", ColorOrange, "Audio/charge_hit");
            }
            return true;
        }

        void DonutStrike(ComponentPlayer player, Vector3 f)
        {
            Vector3 origin = StrikeOrigin();
            Vector3 aim = AimDirection(f);
            FindTargets(origin, aim, 1.5f, 0.78f, true);
            if (m_targets.Count == 0)
            {
                return;
            }
            Vector3 hitPos = BodyCenter(m_targets[0]);
            SpawnBurst(hitPos, ColorPurple, FireworksBlock.Shape.LargeBurst, 0.12f);
            SpawnBurst(hitPos, ColorGold, FireworksBlock.Shape.SmallBurst, 0.1f);
            for (int i = 0; i < m_targets.Count; i++)
            {
                HitBody(m_targets[i], player, DonutPower, DonutImpulse, 0.8f, "TheWorldDonut", ColorGold, "Audio/donut_hit");
            }
        }

        Vector3 ClipMotion(Vector3 start, Vector3 end)
        {
            Vector3 delta = end - start;
            if (delta.LengthSquared() < 1e-8f) return start;
            Vector3 chest = Vector3.UnitY * StandChestHeight;
            var block = m_terrain.Raycast(start + chest, end + chest, false, true, null);
            return block.HasValue ? start + Vector3.Normalize(delta) * MathUtils.Max(0f, block.Value.Distance - 0.15f) : end;
        }

        void ApproachTarget(Vector3 playerPos, float dt)
        {
            // 相机负责选中，玩家胸口负责限制距离，第三人称拉远不会增加射程。
            Vector3 height = Vector3.UnitY * StandChestHeight;
            Vector3 origin = playerPos + height;
            Ray3 ray = new Ray3(m_cameraPos, m_viewDir);
            float best = float.MaxValue;
            Vector3 desired = playerPos + m_viewDir * 1.15f;
            foreach (ComponentBody body in m_bodies.Bodies)
            {
                if (body.Entity == m_player.Entity || !(body.Entity.FindComponent<ComponentHealth>()?.Health > 0f)) continue;
                BoundingBox box = body.BoundingBox;
                float? distance = ray.Intersection(box);
                if (!distance.HasValue || distance.Value >= best) continue;
                Vector3 point = m_cameraPos + m_viewDir * distance.Value;
                if (Vector3.Distance(origin, point) > AssistRange || Vector3.Dot(point - origin, m_viewDir) < -0.25f) continue;
                if (!HasTerrainLineOfSight(origin, box) || !HasTerrainLineOfSight(m_cameraPos, box)) continue;
                best = distance.Value;
                desired = point - height - m_viewDir * 0.65f;
            }
            Vector3 delta = ClipMotion(playerPos, desired) - m_standPos;
            float length = delta.Length();
            if (length > 0.001f)
                m_standPos = ClipMotion(m_standPos, m_standPos + delta * MathUtils.Min(1f, 32f * dt / length));
        }

        void TriggerTimeStop(ComponentGui gui, ComponentPlayer player, double now)
        {
            if (m_freezeActive)
            {
                UnfreezeAll();
            }
            m_freezeActive = true;
            m_freezeEndTime = now + FreezeDuration;
            m_frozenEntities.Clear();
            m_frozenProjectiles.Clear();
            if (m_bodies != null)
            {
                Vector3 center = player.ComponentBody.Position;
                foreach (ComponentBody body in m_bodies.Bodies)
                {
                    if (body == null || body.Entity == null || body.Entity == player.Entity)
                    {
                        continue;
                    }
                    // 其他玩家（联机）不属于被冻结的世界事物，保持其正常行动。
                    if (body.Entity.FindComponent<ComponentPlayer>() != null)
                    {
                        continue;
                    }
                    if (body.Entity.FindComponent<ComponentHealth>() == null)
                    {
                        continue;
                    }
                    if (Vector3.Distance(body.Position, center) > FreezeRadius)
                    {
                        continue;
                    }
                    // 真正的选择性冻结：把该实体所有 IUpdateable 组件临时移出全局更新调度，
                    // 这样 AI、行为、动画、物理、燃烧/回血等全部停摆；解冻时原样加回。
                    FrozenEntity frozen = new FrozenEntity
                    {
                        Body = body
                    };
                    if (m_updates != null)
                    {
                        foreach (IUpdateable updateable in body.Entity.FindComponents<IUpdateable>())
                        {
                            if (updateable == null)
                            {
                                continue;
                            }
                            if (m_updates.m_updateables.ContainsKey(updateable))
                            {
                                m_updates.RemoveUpdateable(updateable);
                                frozen.Updateables.Add(updateable);
                            }
                        }
                    }
                    m_frozenEntities[body] = frozen;
                    SpawnBurst(body.Position + Vector3.UnitY * 1f, ColorTimeStop, FireworksBlock.Shape.SmallBurst, 0.06f);
                }
            }
            FreezeAllProjectiles();
            gui.DisplaySmallMessage("时间停止！", new Color(150, 200, 255), true, true);
            Log.Information("[TheWorld] Time stop triggered, frozen entities=" + m_frozenEntities.Count + ", frozen projectiles=" + m_frozenProjectiles.Count);
        }

        void UpdateTimeStop(double now, float dt)
        {
            if (!m_freezeActive)
            {
                return;
            }
            if (now >= m_freezeEndTime)
            {
                UnfreezeAll();
                return;
            }

            // 清理已在时停期间死亡/被移出世界的实体（例如被玩家击杀），不再恢复它们的更新项。
            List<ComponentBody> dead = null;
            foreach (KeyValuePair<ComponentBody, FrozenEntity> kv in m_frozenEntities)
            {
                ComponentBody body = kv.Key;
                Entity entity = body != null ? body.Entity : null;
                if (entity == null || m_project == null || entity.Project != m_project || !entity.IsAddedToProject)
                {
                    dead = dead ?? new List<ComponentBody>();
                    dead.Add(body);
                }
            }
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    m_frozenEntities.Remove(dead[i]);
                }
            }

            // 敌方投射物：冻结在原位（速度清零），玩家自己的投射物不受影响可继续飞行。
            FreezeAllProjectiles();
            List<Projectile> gone = null;
            foreach (KeyValuePair<Projectile, FrozenProjectile> kv in m_frozenProjectiles)
            {
                Projectile projectile = kv.Key;
                FrozenProjectile frozen = kv.Value;
                if (projectile == null || projectile.ToRemove)
                {
                    gone = gone ?? new List<Projectile>();
                    gone.Add(projectile);
                    continue;
                }
                projectile.Position = frozen.Position;
                projectile.Velocity = Vector3.Zero;
                projectile.Rotation = frozen.Rotation;
                projectile.AngularVelocity = Vector3.Zero;
            }
            if (gone != null)
            {
                for (int i = 0; i < gone.Count; i++)
                {
                    m_frozenProjectiles.Remove(gone[i]);
                }
            }
        }

        /// <summary>记录当前场上的敌方投射物快照并立即刹停，时停结束时恢复原速度。</summary>
        void FreezeAllProjectiles()
        {
            if (m_projectiles == null)
            {
                return;
            }
            Entity owner = m_player != null ? m_player.Entity : null;
            foreach (Projectile projectile in m_projectiles.m_projectiles)
            {
                if (projectile == null || projectile.ToRemove)
                {
                    continue;
                }
                if (owner != null && projectile.OwnerEntity == owner)
                {
                    continue;
                }
                if (m_frozenProjectiles.ContainsKey(projectile))
                {
                    continue;
                }
                FrozenProjectile frozen = new FrozenProjectile
                {
                    Projectile = projectile,
                    Position = projectile.Position,
                    Velocity = projectile.Velocity,
                    Rotation = projectile.Rotation,
                    AngularVelocity = projectile.AngularVelocity
                };
                m_frozenProjectiles[projectile] = frozen;
                projectile.Velocity = Vector3.Zero;
                projectile.AngularVelocity = Vector3.Zero;
            }
        }

        /// <summary>结束时间停止：把被冻结实体的更新项原样归还全局调度，恢复敌方投射物速度并清空记录。</summary>
        void UnfreezeAll()
        {
            bool wasActive = m_freezeActive;
            m_freezeActive = false;
            if (m_updates != null)
            {
                foreach (KeyValuePair<ComponentBody, FrozenEntity> kv in m_frozenEntities)
                {
                    FrozenEntity frozen = kv.Value;
                    ComponentBody body = kv.Key;
                    Entity entity = body != null ? body.Entity : null;
                    if (entity == null || m_project == null || entity.Project != m_project || !entity.IsAddedToProject)
                    {
                        continue;
                    }
                    for (int i = 0; i < frozen.Updateables.Count; i++)
                    {
                        IUpdateable updateable = frozen.Updateables[i];
                        if (updateable != null && !m_updates.m_updateables.ContainsKey(updateable))
                        {
                            m_updates.AddUpdateable(updateable);
                        }
                    }
                }
            }
            m_frozenEntities.Clear();
            if (m_projectiles != null)
            {
                foreach (KeyValuePair<Projectile, FrozenProjectile> kv in m_frozenProjectiles)
                {
                    Projectile projectile = kv.Key;
                    if (projectile == null || projectile.ToRemove)
                    {
                        continue;
                    }
                    projectile.Velocity = kv.Value.Velocity;
                    projectile.AngularVelocity = kv.Value.AngularVelocity;
                }
            }
            m_frozenProjectiles.Clear();
            if (wasActive)
            {
                Log.Information("[TheWorld] Time stop ended, entities restored.");
            }
        }

        void UpdateOverlay(float dt)
        {
            float target = m_freezeActive ? 1f : 0f;
            float step = dt * 3f;
            if (m_overlayAlpha < target)
            {
                m_overlayAlpha = MathUtils.Min(target, m_overlayAlpha + step);
            }
            else if (m_overlayAlpha > target)
            {
                m_overlayAlpha = MathUtils.Max(target, m_overlayAlpha - step);
            }
        }

        static Vector2 GetScreenPixelSize(ViewWidget viewWidget)
        {
            Vector2 size = viewWidget.ActualSize;
            try
            {
                Matrix transform = viewWidget.GlobalTransform;
                Vector2 p0 = Vector2.Transform(Vector2.Zero, transform);
                Vector2 p1 = Vector2.Transform(size, transform);
                Vector2 pixels = p1 - p0;
                if (pixels.X >= 1f && pixels.Y >= 1f)
                {
                    return pixels;
                }
            }
            catch (Exception)
            {
            }
            return size;
        }

        void DrawOverlay(ViewWidget viewWidget, Widget.DrawContext dc)
        {
            if (m_overlayAlpha <= 0.01f)
            {
                return;
            }
            PrimitivesRenderer2D pr = dc.PrimitivesRenderer2D;
            if (pr == null)
            {
                return;
            }
            Vector2 screen = GetScreenPixelSize(viewWidget);
            if (screen.X < 100f || screen.Y < 100f)
            {
                return;
            }
            byte a = (byte)(96f * m_overlayAlpha);
            Color tint = new Color((byte)110, (byte)150, (byte)210, a);
            FlatBatch2D batch = pr.FlatBatch(0, DepthStencilState.None, RasterizerState.CullNone, BlendState.AlphaBlend);
            batch.QueueQuad(
                new Vector2(0f, 0f),
                new Vector2(0f, screen.Y),
                new Vector2(screen.X, screen.Y),
                new Vector2(screen.X, 0f),
                0f,
                tint);
        }
    }
}

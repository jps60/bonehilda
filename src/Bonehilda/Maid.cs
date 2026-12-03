using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Bonehilda;

public sealed class Maid : MonoBehaviour
{
    internal static readonly HashSet<Maid> Loaded = new HashSet<Maid>();
    internal const string HomeKey = "BH_home";
    internal const string ExitingKey = "BH_exiting";
    internal const string ReturningKey = "BH_returning";
    private const string CargoKey = "BH_cargo";
    private const string LastDeliveryKey = "BH_lastDelivery";
    private static readonly MethodInfo RefreshChest = AccessTools.Method(typeof(Container), "CheckForChanges");
    private static readonly FieldInfo WardList = AccessTools.Field(typeof(PrivateArea), "m_allAreas");
    internal ZNetView View { get; private set; } = null!;
    internal bool HasCargo => cargo != null && cargo.GetAllItems().Count > 0;
    internal bool Stepping => ledges.Stepping;
    internal bool CanShooGesture => View && View.IsValid() && SessionSupport.Active && !retiring && !OffDuty
        && !InCoffinPassage(View.GetZDO()) && phase == WorkPhase.None && !audienceActive
        && !character.IsDead() && !GetComponent<MaidSeating>().Attached && !idle.GroundResting
        && GetComponent<RugSweepDraft>()?.HoldIdle != true && GetComponent<StandDustDraft>()?.Busy != true
        && View.GetZDO().GetString("BH_idleEmote").Length == 0
        && (View.GetZDO().GetLong(FeatherDuster.StartKey) == 0
            || (ZNet.instance.GetTime().Ticks - View.GetZDO().GetLong(FeatherDuster.StartKey)) / (double)TimeSpan.TicksPerSecond >= FeatherDuster.Seconds);
    internal bool AvailableForSocial => View && View.IsValid() && !OffDuty && !InCoffinPassage(View.GetZDO())
        && !HasCargo && !audienceActive && job?.Accepted != true && phase == WorkPhase.None && !Stepping
        && !(View.GetZDO().GetBool("BH_taskWork") && View.GetZDO().GetLong("BH_taskUntil") > ZNet.instance.GetTime().Ticks)
        && View.GetZDO().GetZDOID("BH_openDoor") == ZDOID.None;
    internal bool OffDuty => View && View.IsValid() && (View.GetZDO().GetBool(ReturningKey) || View.GetZDO().GetBool("BH_stowing"));
    internal static bool InCoffinPassage(ZDO data) =>
        data.GetBool("BH_entering") || data.GetBool(ExitingKey) || data.GetBool("BH_stowing");
    private Humanoid character = null!;
    private MonsterAI ai = null!;
    private WorkAnimations animations = null!;
    private Inventory cargo = null!;
    private string loadedCargo = "";
    private readonly List<Piece> pieces = new List<Piece>();
    private readonly Dictionary<ZDOID, float> skipped = new Dictionary<ZDOID, float>();
    private readonly Dictionary<string, float> lastSupplied = new Dictionary<string, float>();
    private readonly HashSet<string> fuelRuns = new HashSet<string>();
    private Job? job;
    private float nextScan;
    private float repairSearchAfter;
    private float nextAction;
    private float standUntil;
    private float jobStarted;
    private readonly WorkProgress routeProgress = new WorkProgress();
    private bool JobTimedOut => routeProgress.Expired(Time.time, jobStarted, Plugin.JobTimeout.Value);
    private float repairChainUntil;
    private float nextHomeCheck;
    private bool wasOwner;
    private bool retiring;
    private string waitingReason = "";
    private int scanPieces, scanDeferred, scanReserved, scanRestricted, scanMissingStation, scanNoSupply;
    private float scanMilliseconds;
    private float scanAt = -1f;
    private readonly NavigationProgress navigation = new NavigationProgress();
    private readonly TameCrowd crowd = new TameCrowd();
    private readonly LedgeAssist ledges = new LedgeAssist();
    private bool recoveringRoute;
    private Vector3 recoveryPoint, recoveryGoal;
    private float recoveryUntil;
    private int recoveryAttempts;
    private Vector3 navigationGoal;
    private readonly RepairRetries repairRetries = new RepairRetries();
    private readonly RepairApproach repairApproach = new RepairApproach();
    private readonly RepairApproach supplyApproach = new RepairApproach();
    private readonly RepairApproach coffinApproach = new RepairApproach();
    private readonly RepairRetries coffinRetries = new RepairRetries();
    private readonly SupplyFailures supplyFailures = new SupplyFailures();
    private string supplyLastFailure = "";
    private readonly RepairRetries supplyRetries = new RepairRetries();
    private Piece? supplyApproachTarget;
    private bool repairRouteFailed;
    private float idleSpeed;
    private float wanderUntil;
    private MovementPace pace;
    private readonly IdleActivities idle = new IdleActivities();
    private readonly SocialVisits odinAudience = new SocialVisits();
    private bool audienceActive;
    private float nextAudience, nextAudienceRepair;
    private Job? audienceRepair;
    private readonly RepairApproach audienceApproach = new RepairApproach();
    private readonly RepairRetries audienceRetries = new RepairRetries();
    private readonly DoorTransit doors = new DoorTransit();
    private readonly DoorRoutePlanner doorRoutes = new DoorRoutePlanner();
    private readonly List<Vector3> doorPath = new List<Vector3>();
    private readonly List<Vector3> idlePath = new List<Vector3>();
    private float nextDoorPath;
    private Vector3 doorPathGoal;
    private WorkPhase phase;
    private float phaseEnds;
    private int dressLevel = -1;
    private float lastPetRequest = -10f;
    private Coffin? passageHome;
    private readonly List<CollisionPair> passageCollisions = new List<CollisionPair>();
    private sealed class CollisionPair
    {
        internal Collider Maid = null!;
        internal Collider Cabinet = null!;
    }
    private enum WorkPhase { None, Drawing, Repairing, Recovering, Holstering, Supplying, FinishingSupply }
    private void OnEnable() => Loaded.Add(this);
    private void OnDisable() { EndAudience(); ledges.Reset(); TaskClaims.Release(this); Loaded.Remove(this); }

    private void FixedUpdate()
    {
        if (!SessionSupport.Active || retiring || !View || !View.IsValid() || !View.IsOwner()) { ledges.Reset(); return; }
        ledges.FixedTick(this, Time.fixedDeltaTime);
    }

    private sealed class Job
    {
        internal Piece Piece = null!;
        internal WearNTear? Wear;
        internal SupplyTarget? Supply;
        internal ZNetView View = null!;
        internal bool Accepted;
        internal bool PickupRouteStarted, FailedSupply, Delivered;
    }

    private void Awake()
    {
        View = GetComponent<ZNetView>();
        character = GetComponent<Humanoid>();
        idleSpeed = character.m_speed;
        ai = GetComponent<MonsterAI>();
        animations = GetComponent<WorkAnimations>();
        cargo = new Inventory("Bonehilda's hands", null!, 1, 1);
        character.m_onDeath += () => { TaskClaims.Release(this); DropCargo(); };
        View.Register<ZDOID>("BH_ToggleReturn", ToggleReturn);
    }

    private void Start()
    {
        Visuals.Dress(transform);
        // Keep the native interaction/rename behavior, with concise command feedback.
        var tame = GetComponent<Tameable>();
        tame.m_nameBeforeText = false;
        tame.m_tameTextGetter = () => OffDuty ? "On duty" : "Off duty";
        if (View && View.IsValid() && View.IsOwner())
        {
            character.SetTamed(true);
            EnsureDefaultName();
        }
    }

    internal void Bind(Coffin coffin, bool emerge = false)
    {
        View.GetZDO().Set(HomeIdentity.Key, HomeIdentity.Ensure(coffin.View.GetZDO()));
        View.GetZDO().Set(HomeKey, coffin.View.GetZDO().m_uid);
        View.GetZDO().Set("BH_homePosition", coffin.transform.position);
        character.SetLevel(coffin.Level); // Character level 1/2/3 means zero/one/two stars.
        View.GetZDO().Set(ExitingKey, emerge);
        if (emerge) View.GetZDO().Set("BH_exitStarted", ZNet.instance.GetTime().Ticks);
        character.SetTamed(true);
        EnsureDefaultName();
    }

    private void LateUpdate()
    {
        if (!character || dressLevel == character.GetLevel()) return;
        dressLevel = character.GetLevel();
        DressVisuals.SetTier(transform, dressLevel - 1);
    }

    internal void RequestReturn(Humanoid user) => View.InvokeRPC("BH_ToggleReturn", user.GetZDOID());

    private void ToggleReturn(long sender, ZDOID playerId)
    {
        if (!SessionSupport.Active) return;
        if (!View.IsValid() || !View.IsOwner() || character.IsDead() || Time.time - lastPetRequest < 0.5f) return;
        var playerObject = ZNetScene.instance.FindInstance(playerId);
        var player = playerObject ? playerObject.GetComponent<Player>() : null;
        if (!player || player!.GetComponent<ZNetView>().GetZDO().GetOwner() != sender || Vector3.Distance(player.transform.position, transform.position) > 4f) return;
        lastPetRequest = Time.time;
        if (View.GetZDO().GetBool("BH_stowing"))
        {
            var homeObject = ZNetScene.instance.FindInstance(View.GetZDO().GetZDOID(HomeKey));
            var coffin = homeObject ? homeObject.GetComponent<Coffin>() : null;
            if (coffin)
            {
                if (!coffin!.View.IsOwner()) coffin.View.ClaimOwnership();
                coffin.Resume();
            }
        }
        SetReturning(!View.GetZDO().GetBool(ReturningKey));
    }

    private void SetReturning(bool returning)
    {
        StopNavigation();
        var data = View.GetZDO();
        data.Set(ReturningKey, returning);
        if (!returning && data.GetBool("BH_entering"))
        {
            data.Set(ExitingKey, true);
            data.Set("BH_exitStarted", ZNet.instance.GetTime().Ticks);
        }
        else data.Set(ExitingKey, false);
        data.Set("BH_entering", false);
        CancelJob();
    }

    internal void SaveStored(ZDO home)
    {
        home.Set("BH_storedHealth", character.GetHealth());
        home.Set("BH_storedName", View.GetZDO().GetString("TamedName"));
        home.Set("BH_storedNameAuthor", View.GetZDO().GetString("TamedNameAuthor"));
        home.Set("BH_storedLastDelivery", View.GetZDO().GetLong(LastDeliveryKey));
        home.Set("BH_storedNextDust", View.GetZDO().GetLong(IdleActivities.NextVisitKey));
        home.Set("BH_favoriteRest", View.GetZDO().GetZDOID("BH_favoriteRest"));
        home.Set("BH_favoriteRestPoint", View.GetZDO().GetVec3("BH_favoriteRestPoint", Vector3.zero));
        home.Set("BH_lastWorkSupply", View.GetZDO().GetBool("BH_lastWorkSupply", true));
        home.Set("BH_workStreak", View.GetZDO().GetInt("BH_workStreak"));
        home.Set("BH_lastSocial", View.GetZDO().GetZDOID("BH_lastSocial"));
        home.Set("BH_lastSocialUntil", View.GetZDO().GetLong("BH_lastSocialUntil"));
        home.Set("BH_nextVoice", View.GetZDO().GetLong("BH_nextVoice"));
    }

    internal void RestoreStored(ZDO home)
    {
        character.SetHealth(Mathf.Clamp(home.GetFloat("BH_storedHealth", character.GetMaxHealth()), 0.1f, character.GetMaxHealth()));
        View.GetZDO().Set("TamedName", home.GetString("BH_storedName", "Bonehilda"));
        View.GetZDO().Set("TamedNameAuthor", home.GetString("BH_storedNameAuthor"));
        View.GetZDO().Set(LastDeliveryKey, home.GetLong("BH_storedLastDelivery"));
        View.GetZDO().Set(IdleActivities.NextVisitKey, home.GetLong("BH_storedNextDust"));
        View.GetZDO().Set("BH_favoriteRest", home.GetZDOID("BH_favoriteRest"));
        View.GetZDO().Set("BH_favoriteRestPoint", home.GetVec3("BH_favoriteRestPoint", Vector3.zero));
        View.GetZDO().Set("BH_lastWorkSupply", home.GetBool("BH_lastWorkSupply", true));
        View.GetZDO().Set("BH_workStreak", home.GetInt("BH_workStreak"));
        View.GetZDO().Set("BH_lastSocial", home.GetZDOID("BH_lastSocial"));
        View.GetZDO().Set("BH_lastSocialUntil", home.GetLong("BH_lastSocialUntil"));
        View.GetZDO().Set("BH_nextVoice", home.GetLong("BH_nextVoice"));
    }

    private void EnsureDefaultName()
    {
        var data = View.GetZDO();
        if (data.GetBool("BH_defaultNameSet")) return;
        var current = data.GetString("TamedName");
        if (string.IsNullOrEmpty(current) || Plugin.LegacySkeletonNames.Contains(current))
        {
            data.Set("TamedName", "Bonehilda");
            data.Set("TamedNameAuthor", "host");
        }
        data.Set("BH_defaultNameSet", true);
    }

    private void Update()
    {
        if (!SessionSupport.Active || retiring || !View || !View.IsValid() || !View.IsOwner() || character.IsDead())
        {
            StopNavigation();
            SetCoffinPassage(null);
            wasOwner = false;
            return;
        }
        if (!wasOwner)
        {
            nextHomeCheck = Time.time + 10f;
            TaskClaims.Release(this);
            StopNavigation();
            GetComponent<MaidSeating>().RecoverSavedPose();
            ResetPath(); nextScan = Time.time;
            ai.m_randomMoveInterval = Plugin.WanderInterval.Value;
            ai.ResetRandomMovement();
            // Discard local plans after an ownership handoff; committed cargo/cooldown live in the ZDO.
            job = null;
            phase = WorkPhase.None;
            animations.SetHammer(false, false);
            idle.Cancel(this);
            wasOwner = true;
        }
        waitingReason = "";
        ClearCombatState();
        EnsureDefaultName();
        LoadCargo();
        SetPace(OffDuty ? MovementPace.Idle : MovementPolicy.Select(job?.Accepted == true, job?.Wear, HasCargo));
        TaskClaims.Refresh(this);
        var homeId = View.GetZDO().GetZDOID(HomeKey);
        // Validate every maid, including unbound legacy/spawned instances and
        // those occupied with a door. Only the server knows unloaded links.
        if (Time.time >= nextHomeCheck)
        {
            nextHomeCheck = Time.time + 10f;
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.instance.GetServerPeerID(), Network.CheckRpc, View.GetZDO().m_uid, homeId);
            if (retiring || !View || !View.IsValid()) return;
        }
        // Finish a door she opened before resuming work, idle, or dismissal.
        if (doors.Tick(this, ai, Time.deltaTime)) return;
        if (Stepping) { ai.StopMoving(); return; }
        if (Time.time < standUntil) { StopNavigation(); ai.StopMoving(); return; }
        if (homeId == ZDOID.None) { waitingReason = "waiting for server home-link recovery"; SetCoffinPassage(null); CancelJob(); return; }
        var homeObject = ZNetScene.instance.FindInstance(homeId);
        if (!homeObject)
        {
            waitingReason = "home is not loaded; waiting for server link validation";
            SetCoffinPassage(null);
            CancelJob();
            return;
        }
        var home = homeObject.GetComponent<Coffin>();
        if (!home || !home.View.IsValid()) { SetCoffinPassage(null); CancelJob(); return; }
        // A duplicate left by an interrupted spawn can never perform work.
        if (!HomeIdentity.IsPair(home.View.GetZDO(), View.GetZDO()))
        {
            waitingReason = "home identity or reciprocal link mismatch; awaiting server recovery";
            SetCoffinPassage(null);
            CancelJob();
            return;
        }
        var delta = Time.deltaTime;
        SetCoffinPassage(InCoffinPassage(View.GetZDO()) ? home : null);
        if (character.GetLevel() != home.Level) character.SetLevel(home.Level);
        if (View.GetZDO().GetBool("BH_stowing"))
        {
            StopNavigation();
            ai.StopMoving();
            if (home.View.GetZDO().GetBool(Coffin.DismissedKey)) return;
            View.GetZDO().Set("BH_stowing", false);
            View.GetZDO().Set(ReturningKey, false);
            View.GetZDO().Set("BH_entering", false);
            View.GetZDO().Set(ExitingKey, true);
            View.GetZDO().Set("BH_exitStarted", ZNet.instance.GetTime().Ticks);
        }
        if (View.GetZDO().GetBool(ReturningKey)) { ReturnToCoffin(home, delta); return; }
        if (View.GetZDO().GetBool(ExitingKey))
        {
            var exit = home.ExitPosition;
            var direction = exit - transform.position;
            direction.y = 0;
            var elapsed = (ZNet.instance.GetTime().Ticks - View.GetZDO().GetLong("BH_exitStarted")) / (double)TimeSpan.TicksPerSecond;
            if (!home.DoorOpen) { StopNavigation(); ai.StopMoving(); return; }
            if (direction.magnitude > (elapsed > 7 ? .65f : .3f) && Vector3.Distance(transform.position, home.transform.position) < 5f)
            {
                Navigate(exit, delta, .25f, elapsed <= 7, home);
                return;
            }
            View.GetZDO().Set(ExitingKey, false);
            StopNavigation();
            SetCoffinPassage(null);
            nextScan = Time.time;
        }
        if (!MaintenancePolicy.InRadius((transform.position - home.transform.position).sqrMagnitude, Plugin.Radius.Value + 1f))
        {
            CancelJob();
            Navigate(home.ApproachPosition, delta, 1f);
            return;
        }

        if (TickAudience(home, delta)) return;
        if (phase != WorkPhase.None)
        {
            StopNavigation();
            UpdateWork(home);
            // A repair can hand off directly to the next damaged piece.
            if (phase != WorkPhase.None) return;
        }
        if (job != null && (repairRouteFailed || !Valid(job, home) || JobTimedOut))
        {
            if (job.Supply != null && (repairRouteFailed || JobTimedOut)) job.FailedSupply = true;
            var preserveIdle = !job.Accepted;
            if (!job.Wear || !ContinueRepairs(home)) CancelJob(preserveIdle);
        }
        // Repair cooldown limits swings, not the walk to the next repair.
        // Supply pickups and transfers still finish their interaction pause.
        if (Time.time < nextAction && (job == null || !job.Wear)) { StopNavigation(); ai.StopMoving(); return; }
        if (job == null && cargo.GetAllItems().Count > 0)
        {
            // Reuse carried supplies at another eligible consumer before
            // attempting a potentially blocked return to the coffin.
            if (Time.time >= nextScan)
            {
                nextScan = Time.time + Plugin.ScanInterval.Value;
                job = FindJob(home, suppliesOnly: true);
                if (job != null) { jobStarted = Time.time; ResetRepairRoute(); }
            }
            if (job == null)
            {
                idle.Cancel(this);
                var access = WorkPoint(home.Piece);
                if (WalkTo(access, delta, home.Piece)) ReturnCargo(home);
                return;
            }
        }
        if (job == null && Time.time >= nextScan)
        {
            nextScan = Time.time + Plugin.ScanInterval.Value;
            job = FindJob(home);
            jobStarted = Time.time;
            ResetRepairRoute();
            if (job?.Accepted == true) idle.Cancel(this);
        }
        if (job != null && !job.Accepted)
        {
            // A work piece is only a candidate until there is a usable
            // sightline and route. Keep idle animations/claims during searches.
            var targetPoint = job.Wear ? RepairPoint(job.Piece) : job.Supply?.Port ? job.Supply!.Port!.position : WorkPoint(job.Piece);
            var ready = job.Wear ? WithinRepairReach(job.Piece, targetPoint) : WithinWorkReach(job.Piece, targetPoint);
            var route = ready ? RepairApproach.Result.Ready : job.Wear
                ? repairApproach.Tick(this, ai, home, job.Piece, out _)
                : SupplyRoute(home, job.Piece, targetPoint, out _);
            if (route == RepairApproach.Result.Ready && TaskClaims.TryClaim(this, job.Piece,
                    job.Wear ? "repair" : "supply: " + job.Supply!.Kind, work: true))
            {
                job.Accepted = true;
                if (job.Supply?.Fuel == true) fuelRuns.Add(SupplyKey(job));
                jobStarted = Time.time;
                idle.Cancel(this);
                StopNavigation();
            }
            else
            {
                if (route == RepairApproach.Result.Failed)
                {
                    if (job.Wear) RetryRepairApproach();
                    else RetrySupplyApproach();
                }
                // Keep the hammer between chained repairs while a brief route
                // search completes, but stow it before resuming cosmetic idles.
                if (animations.HammerDrawn)
                {
                    if (!repairRouteFailed && Time.time < repairChainUntil) { ai.StopMoving(); return; }
                    animations.SetHammer(false);
                }
                if (HasCargo) { idle.Cancel(this); StopNavigation(); ai.StopMoving(); }
                else TickIdle(home, delta);
                return;
            }
        }
        if (job == null)
        {
            TickIdle(home, delta);
            return;
        }
        if (Time.time < standUntil) { StopNavigation(); ai.StopMoving(); return; }
        SetPace(MovementPolicy.Select(job.Accepted, job.Wear, HasCargo));
        if (job.Supply != null && cargo.GetAllItems().Count == 0)
        {
            var access = WorkPoint(home.Piece);
            if (WalkTo(access, delta, home.Piece))
            {
                // The destination must be reachable from the actual pickup
                // position, not just from where she first noticed the job.
                if (!job.PickupRouteStarted) { supplyApproach.Reset(); job.PickupRouteStarted = true; }
                var destination = job.Supply.Port ? job.Supply.Port!.position : WorkPoint(job.Piece);
                var route = SupplyRoute(home, job.Piece, destination, out _);
                if (route == RepairApproach.Result.Ready) PickUpSupply(home, job.Supply);
                else if (route == RepairApproach.Result.Failed) RetrySupplyApproach();
            }
            return;
        }
        var port = job.Supply?.Port;
        var point = job.Wear ? RepairPoint(job.Piece) : port ? port!.position : WorkPoint(job.Piece);
        if (!WalkTo(point, delta, job.Piece, job.Wear) || Time.time < nextAction) return;
        ai.LookAt(point);
        if (job.Wear)
        {
            if (animations.HammerDrawn)
            {
                var facing = point - transform.position; facing.y = 0;
                if (facing.sqrMagnitude > .01f && Vector3.Dot(transform.forward, facing.normalized) < .65f) return;
                SwingHammer();
            }
            else
            {
                animations.SetHammer(true);
                SetPhase(WorkPhase.Drawing, 1f);
            }
        }
        else if (job.Supply != null && SupplyReady())
        {
            animations.Interact();
            SetPhase(WorkPhase.Supplying, 0.25f);
        }
    }

    private void TickIdle(Coffin home, float delta)
    {
        SetPace(MovementPace.Idle);
        if (GetComponent<RugSweepDraft>().HoldIdle) { idle.Cancel(this); StopNavigation(); ai.StopMoving(); return; }
        if (GetComponent<StandDustDraft>().Hold(ai, delta)) { idle.Cancel(this); return; }
        if (Plugin.Wander.Value)
        {
            ai.m_randomMoveRange = MaintenancePolicy.WanderRange(Plugin.WanderRadius.Value, Plugin.Radius.Value);
            ai.m_randomMoveInterval = Plugin.WanderInterval.Value;
            if (idle.Tick(this, ai, home, pieces, delta)) return;
            TickWander(home, delta);
        }
        else
        {
            idle.Cancel(this);
            if (Vector3.Distance(transform.position, home.transform.position) > 3f) Navigate(home.ApproachPosition, delta, 1f);
            else { StopNavigation(); ai.StopMoving(); }
        }
    }

    private bool TickAudience(Coffin home, float delta)
    {
        if (!Plugin.SocialVisits.Value || OdinWatch.Loaded.Count == 0) { EndAudience(); return false; }
        if (job?.Accepted == true && job.Wear && job.Wear!.GetHealthPercentage() <= .25f && Valid(job, home))
        { EndAudience(); return false; }
        if (!audienceActive)
        {
            if (Time.time < nextAudience) return false;
            nextAudience = Time.time + 3f;
            if (!odinAudience.TryBegin(this, home, odinOnly: true)) return false;
            CancelJob(preserveAudience: true, defer: false);
            audienceActive = true; nextAudienceRepair = 0;
        }
        // Check critical work in the background without dropping the kneel for
        // unreachable damage. A validated critical repair alone preempts Odin.
        if (audienceRepair == null && Time.time >= nextAudienceRepair)
        {
            audienceRepair = FindJob(home, criticalOnly: true);
            audienceApproach.Reset(); audienceRetries.Reset();
            nextAudienceRepair = Time.time + Plugin.ScanInterval.Value;
        }
        if (audienceRepair != null)
        {
            if (!Valid(audienceRepair, home) || audienceRepair.Wear!.GetHealthPercentage() > .25f) audienceRepair = null;
            else
            {
                var result = WithinRepairReach(audienceRepair.Piece, RepairPoint(audienceRepair.Piece))
                    ? RepairApproach.Result.Ready : audienceApproach.Tick(this, ai, home, audienceRepair.Piece, out _);
                if (result == RepairApproach.Result.Ready && TaskClaims.TryClaim(this, audienceRepair.Piece, "critical repair", work: true))
                {
                    var critical = audienceRepair;
                    EndAudience(); job = critical; job.Accepted = true;
                    jobStarted = Time.time; phase = WorkPhase.None; ResetRepairRoute(); StopNavigation();
                    return false;
                }
                if (result == RepairApproach.Result.Failed)
                {
                    if (!audienceRetries.TryAgain())
                    {
                        skipped[audienceRepair.View.GetZDO().m_uid] = Time.time + 60f;
                        audienceRepair = null;
                    }
                    audienceApproach.Retry();
                }
            }
        }
        SetPace(MovementPace.Idle);
        if (odinAudience.Tick(this, ai, home, delta)) return true;
        EndAudience(); nextScan = Time.time;
        return false;
    }

    private void EndAudience()
    {
        if (audienceActive) { odinAudience.Cancel(this); StopNavigation(); }
        audienceActive = false; audienceRepair = null; audienceApproach.Reset(); audienceRetries.Reset();
    }

    private void TickWander(Coffin home, float delta)
    {
        if (!ai.m_reachedRandomMoveTarget && (Time.time >= wanderUntil
            || !MaintenancePolicy.InRadius((ai.m_randomMoveTarget - home.transform.position).sqrMagnitude, ai.m_randomMoveRange)
            || Vector3.Distance(transform.position, ai.m_randomMoveTarget) <= .5f))
        {
            ai.m_reachedRandomMoveTarget = true;
            StopNavigation();
        }
        // Finish a walk before rolling the next destination. Sample the whole
        // disk rather than the native outer ring, then validate the actual floor.
        if (ai.m_reachedRandomMoveTarget)
        {
            ai.m_randomMoveUpdateTimer = Mathf.Max(0f, ai.m_randomMoveUpdateTimer - delta);
            if (ai.m_randomMoveUpdateTimer <= 0f) PickWander(home);
        }
        if (!ai.m_reachedRandomMoveTarget) Navigate(ai.m_randomMoveTarget, delta, .35f);
        else { StopNavigation(); ai.StopMoving(); }
    }

    private void PickWander(Coffin home)
    {
        ai.m_randomMoveUpdateTimer = 3f;
        var bestShelter = -1;
        var best = Vector3.zero;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var disk = UnityEngine.Random.insideUnitCircle * ai.m_randomMoveRange;
            var candidate = home.transform.position + new Vector3(disk.x, 0, disk.y);
            var cap = Mathf.Sqrt(Mathf.Max(0, Plugin.Radius.Value * Plugin.Radius.Value - disk.sqrMagnitude));
            foreach (var referenceY in new[] { transform.position.y, home.transform.position.y + cap - 1.2f })
            {
                if (!IdleActivities.Floor(candidate, referenceY, out var point, Plugin.Radius.Value * 2f + 2f)
                    || !MaintenancePolicy.InRadius((point - home.transform.position).sqrMagnitude, ai.m_randomMoveRange)
                    || !Allowed(point, home.Piece.GetCreator()) || Vector3.Distance(point, transform.position) < 1f
                    || !CanIdleApproach(home, point)) continue;
                var shelter = IdleShelter.Tier(point);
                if (shelter > bestShelter) { best = point; bestShelter = shelter; }
                break;
            }
            if (bestShelter == 2 || !Plugin.PreferShelter.Value && bestShelter >= 0) break;
        }
        if (bestShelter < 0) return;
        ai.m_randomMoveTarget = best;
        ai.m_reachedRandomMoveTarget = false;
        ai.m_randomMoveUpdateTimer = UnityEngine.Random.Range(Plugin.WanderInterval.Value, Plugin.WanderInterval.Value * 1.5f);
        wanderUntil = Time.time + MaintenancePolicy.IdleTravelBudget(Vector3.Distance(transform.position, best), 20f);
    }

    private void SetPace(MovementPace value)
    {
        pace = value;
        character.m_speed = value == MovementPace.Supply ? Plugin.PlayerWalkSpeed : idleSpeed;
        character.SetRun(false);
    }

    private void ReturnToCoffin(Coffin home, float delta)
    {
        if (job != null || phase != WorkPhase.None) CancelJob();
        if (Time.time < nextAction) { StopNavigation(); ai.StopMoving(); return; }
        var data = View.GetZDO();
        if (!data.GetBool("BH_entering"))
        {
            var front = home.ApproachPosition;
            var distance = front - transform.position; distance.y = 0;
            var local = home.transform.InverseTransformPoint(transform.position);
            // BaseAI stops within at least 0.5 m, even when asked for 0.2 m.
            // Accept a wider staging area and steer directly for the final few steps.
            if (distance.magnitude > 0.85f || Mathf.Abs(local.x) > 0.55f || Mathf.Abs(local.y) > 0.8f)
            {
                // The final navmesh node can end short of a coffin on player-built flooring.
                // Walk the remaining clear stretch, but keep pathfinding around furniture.
                var clearApproach = distance.sqrMagnitude <= 16f && Mathf.Abs(local.y) <= .8f
                    && !Physics.SphereCast(transform.position + Vector3.up * .5f, .28f, distance.normalized,
                        out _, distance.magnitude, LayerMask.GetMask("piece", "terrain", "static_solid"));
                Navigate(front, delta, .65f, clearApproach || MaintenancePolicy.NearCoffinApproach(local.x, local.y, local.z), home);
                return;
            }
            ai.StopMoving();
            StopNavigation();
            if (home.Chest.IsInUse()) return;
            if (cargo.GetAllItems().Count > 0) { ReturnCargo(home); return; }
            if (!home.View.IsOwner()) home.View.ClaimOwnership();
            if (!home.View.IsOwner()) return;
            home.HoldDoor();
            if (!home.DoorOpen) return;
            data.Set("BH_entering", true);
            SetCoffinPassage(home);
        }
        if (!home.View.IsOwner()) home.View.ClaimOwnership();
        if (!home.View.IsOwner()) { StopNavigation(); ai.StopMoving(); return; }
        home.HoldDoor();
        var inside = home.transform.InverseTransformPoint(transform.position);
        if (!MaintenancePolicy.InsideCoffin(inside.x, inside.y, inside.z)) { Navigate(home.InteriorPosition, delta, .02f, true, home); return; }
        StopNavigation();
        ai.StopMoving();
        home.Store(this);
    }

    private void SetCoffinPassage(Coffin? home)
    {
        if (passageHome == home) return;
        foreach (var pair in passageCollisions)
            if (pair.Maid && pair.Cabinet) Physics.IgnoreCollision(pair.Maid, pair.Cabinet, false);
        passageCollisions.Clear();
        passageHome = home;
        if (!home) return;
        // Imported capsule sizes can exceed the cabinet's interior depth. Only
        // ignore this coffin's frame/door during passage; keep floors, the ramp,
        // terrain, and every other structure solid.
        foreach (var body in GetComponentsInChildren<Collider>())
        {
            if (!body.enabled || body.isTrigger) continue;
            foreach (var cabinet in home!.GetComponentsInChildren<Collider>())
            {
                if (!cabinet.enabled || cabinet.isTrigger || cabinet.name == "BH_CoffinFloor" || cabinet.name == "BH_EntryRamp") continue;
                Physics.IgnoreCollision(body, cabinet, true);
                passageCollisions.Add(new CollisionPair { Maid = body, Cabinet = cabinet });
            }
        }
    }

    private void OnDestroy() => SetCoffinPassage(null);

    private bool SupplyReady() => MaintenancePolicy.SupplyReady(ZNet.instance.GetTime().Ticks,
        View.GetZDO().GetLong(LastDeliveryKey, 0), Plugin.SupplyInterval.Value);

    private void SetPhase(WorkPhase value, float seconds)
    {
        phase = value;
        phaseEnds = Time.time + seconds;
    }

    private void ClearCombatState()
    {
        if (ai.IsAlerted() || View.GetZDO().GetBool("alert"))
        {
            ai.SetAlerted(false);
            // BaseAI's skipped update can leave the network flag different
            // from its local field after a save/load or ownership handoff.
            View.GetZDO().Set("alert", false);
            // Alerted RandomMovement runs and immediately picks another route
            // on arrival. Discard that route when recovering an existing maid.
            ai.ResetRandomMovement();
            ai.StopMoving();
        }
        ai.m_targetCreature = null!;
        ai.m_targetStatic = null!;
        if (ai.HaveTarget()) ai.SetTargetInfo(ZDOID.None);
    }

    private void UpdateWork(Coffin home)
    {
        ai.StopMoving();
        if (job == null || !job.Piece || !job.View || !job.View.IsValid()) { CancelJob(); return; }
        var port = job.Supply?.Port;
        var point = job.Wear ? RepairPoint(job.Piece) : port ? port!.position : WorkPoint(job.Piece);
        ai.LookAt(point);
        if (Time.time < phaseEnds) return;
        switch (phase)
        {
            case WorkPhase.Drawing:
                if (!Valid(job, home) || !WithinRepairReach(job.Piece, point)) { CancelJob(); return; }
                SwingHammer();
                break;
            case WorkPhase.Repairing:
                // Commit at the swing, after checking the target again. No combat attack is started.
                if (Valid(job, home) && WithinRepairReach(job.Piece, point) && job.Wear!.Repair())
                {
                    WorkSounds.Repair(job.Piece);
                    RememberWork(false);
                }
                nextAction = Time.time + Plugin.WorkInterval.Value;
                SetPhase(WorkPhase.Recovering, 0.35f);
                break;
            case WorkPhase.Recovering:
                if (ContinueRepairs(home)) break;
                animations.SetHammer(false);
                SetPhase(WorkPhase.Holstering, 1f);
                break;
            case WorkPhase.Supplying:
                if (Valid(job, home) && WithinWorkReach(job.Piece, point) && SupplyReady()) DeliverSupply(home, job);
                SetPhase(WorkPhase.FinishingSupply, 0.3f);
                break;
            case WorkPhase.FinishingSupply:
                if (job.Delivered) ContinueSupplies(home);
                else CancelJob();
                break;
            default:
                CancelJob();
                break;
        }
    }

    private void SwingHammer()
    {
        animations.Repair();
        SetPhase(WorkPhase.Repairing, .25f);
    }

    private bool ContinueRepairs(Coffin home)
    {
        // Do not immediately revisit the piece just attempted (including rain
        // damage or a rejected repair). Keep the existing retry cooldown.
        var wasWorking = job?.Accepted == true;
        SkipCurrentJob();
        var next = FindJob(home);
        nextScan = Time.time;
        if (next == null) return false;
        job = next;
        jobStarted = Time.time;
        if (wasWorking) repairChainUntil = Time.time + 1f;
        if (next.Supply != null && animations.HammerDrawn)
        {
            animations.SetHammer(false);
            nextAction = Mathf.Max(nextAction, Time.time + 1f);
        }
        ResetRepairRoute();
        phase = WorkPhase.None;
        if (wasWorking) StopNavigation();
        return true;
    }

    private void DeliverSupply(Coffin home, Job delivery)
    {
        // Inventory and native owner handler run synchronously on one peer, with capacity rechecked.
        if (!CanTransfer(home)) return;
        if (!home.View.IsOwner()) home.View.ClaimOwnership();
        if (!home.View.IsOwner()) return;
        if (!delivery.View.IsOwner()) delivery.View.ClaimOwnership();
        if (!delivery.View.IsOwner() || !CanTransfer(home) || !Valid(delivery, home)) return;
        var item = cargo.GetAllItems().FirstOrDefault();
        if (item == null || !delivery.Supply!.Matches(item)) return;
        if (!delivery.Supply.Deliver(item)) { delivery.FailedSupply = true; return; }
        delivery.Delivered = true;
        cargo.RemoveItem(item, 1);
        SaveCargo();
        if (delivery.Supply.Fuel && !delivery.Supply.NeedsItem) fuelRuns.Remove(SupplyKey(delivery));
        View.GetZDO().Set(LastDeliveryKey, ZNet.instance.GetTime().Ticks);
        View.GetZDO().Set("BH_deliveries", View.GetZDO().GetInt("BH_deliveries") + 1);
        View.GetZDO().Set("BH_lastDeliveredItem", Utils.GetPrefabName(delivery.Supply!.Resource.gameObject));
        View.GetZDO().Set("BH_lastDeliveryTarget", delivery.View.GetZDO().m_uid);
        lastSupplied[SupplyKey(delivery)] = Time.time;
        WorkSounds.Supplied(delivery.Supply);
        supplyFailures.Succeeded(delivery.View.GetZDO().m_uid.ToString());
        RememberWork(true);
    }

    private void ContinueSupplies(Coffin home)
    {
        var current = job!;
        var next = FindJob(home);
        var stocked = current.Supply != null && home.Chest.GetInventory().GetAllItems().Any(current.Supply.Matches);
        var keep = SupplyContinuation.Keep(Valid(current, home), stocked,
            next == null ? int.MaxValue : WorkPriority(next), WorkPriority(current));
        if (!keep) TaskClaims.Release(this, current.Piece);
        // Successful deliveries never enter the failed-target skip list. Keep
        // the reservation and immediately fetch another item if work remains.
        job = keep ? current : next;
        if (job != null) { job.Delivered = false; job.PickupRouteStarted = false; }
        phase = WorkPhase.None; jobStarted = Time.time; nextScan = Time.time;
        ResetRepairRoute(); StopNavigation();
    }

    private void RememberWork(bool supplied)
    {
        var data = View.GetZDO();
        var streak = data.GetBool("BH_lastWorkSupply", true) == supplied ? data.GetInt("BH_workStreak") + 1 : 1;
        data.Set("BH_lastWorkSupply", supplied);
        data.Set("BH_workStreak", Mathf.Min(3, streak));
    }

    private int WorkPriority(Job candidate)
    {
        if (!Plugin.NaturalRoutines.Value) return candidate.Supply?.Fuel == true ? 0 : candidate.Supply != null ? 1 : 2;
        var data = View.GetZDO();
        return RoutinePolicy.WorkPriority(candidate.Supply != null, candidate.Wear && candidate.Wear!.GetHealthPercentage() <= .25f,
            candidate.Supply?.Depleted == true, RoutinePolicy.NextPreference(data.GetBool("BH_lastWorkSupply", true), data.GetInt("BH_workStreak")),
            candidate.Supply?.Fuel == true);
    }

    private Job? FindJob(Coffin home, bool suppliesOnly = false, bool criticalOnly = false)
    {
        var scanStart = System.Diagnostics.Stopwatch.GetTimestamp();
        scanAt = Time.time;
        scanPieces = scanDeferred = scanReserved = scanRestricted = scanMissingStation = scanNoSupply = 0;
        var stock = new HashSet<string>((HasCargo ? cargo : home.Chest.GetInventory()).GetAllItems()
            .Where(item => item.m_dropPrefab).Select(item => Utils.GetPrefabName(item.m_dropPrefab)), StringComparer.Ordinal);
        var allowRepairs = !suppliesOnly && RoutinePolicy.RepairSearchAllowed(Time.time, repairSearchAfter);
        pieces.Clear();
        Piece.GetAllPiecesInRadius(home.transform.position, Plugin.Radius.Value, pieces);
        TaskClaims.ObserveRecent();
        Job? best = null;
        var bestDistance = float.MaxValue;
        var bestRecent = long.MaxValue;
        foreach (var piece in pieces)
        {
            if (!piece || !piece.IsPlacedByPlayer()) continue;
            scanPieces++;
            if (!Allowed(piece.transform.position, home.Piece.GetCreator())) { scanRestricted++; continue; }
            var view = piece.GetComponent<ZNetView>();
            if (!view || !view.IsValid()) continue;
            if (skipped.TryGetValue(view.GetZDO().m_uid, out var until) && Time.time < until) { scanDeferred++; continue; }
            if (!TaskClaims.Available(this, piece, work: true)) { scanReserved++; continue; }
            var wear = piece.GetComponent<WearNTear>();
            var damaged = wear && MaintenancePolicy.NeedsRepair(wear.GetHealthPercentage());
            var hasStation = !damaged || !allowRepairs || !Plugin.Repair.Value || HasRepairStation(piece);
            if (!hasStation) scanMissingStation++;
            if (criticalOnly && (!damaged || wear!.GetHealthPercentage() > .25f || !hasStation)) continue;
            var candidate = new Job { Piece = piece, View = view };
            var options = criticalOnly ? Array.Empty<SupplyTarget>() : SupplyTarget.ForPiece(piece).ToArray();
            foreach (var option in options)
                if (!option.NeedsItem) fuelRuns.Remove(view.GetZDO().m_uid + ":" + option.Kind);
            candidate.Supply = options
                .Where(option => !criticalOnly && Enabled(option) && option.NeedsItem
                    && (!option.Fuel || HasCargo || option.LowFuel || fuelRuns.Contains(view.GetZDO().m_uid + ":" + option.Kind))
                    && stock.Contains(Utils.GetPrefabName(option.Resource.gameObject)))
                .OrderByDescending(option => option.Depleted).ThenByDescending(option => option.Fuel)
                .ThenBy(option => lastSupplied.TryGetValue(view.GetZDO().m_uid + ":" + option.Kind, out var time) ? time : float.MinValue)
                .FirstOrDefault();
            if (!criticalOnly && candidate.Supply == null && options.Any(option => Enabled(option) && option.NeedsItem
                && !stock.Contains(Utils.GetPrefabName(option.Resource.gameObject)))) scanNoSupply++;
            var criticalRepair = (Plugin.NaturalRoutines.Value || criticalOnly) && allowRepairs && (criticalOnly || !HasCargo) && Plugin.Repair.Value
                && damaged && wear!.GetHealthPercentage() <= .25f && hasStation;
            if (criticalRepair) { candidate.Supply = null; candidate.Wear = wear; }
            else if (candidate.Supply == null)
            {
                if (allowRepairs && Plugin.Repair.Value && damaged && hasStation) candidate.Wear = wear;
                else continue;
            }
            var distance = (piece.transform.position - transform.position).sqrMagnitude;
            var recent = TaskClaims.Recent(piece);
            if (best != null && (WorkPriority(candidate) > WorkPriority(best)
                || WorkPriority(candidate) == WorkPriority(best) && !TaskClaimPolicy.Prefer(recent, distance, bestRecent, bestDistance))) continue;
            best = candidate;
            bestDistance = distance;
            bestRecent = recent;
        }
        // Bound the temporary cooldown cache in long-running worlds.
        foreach (var key in skipped.Where(x => x.Value < Time.time).Select(x => x.Key).ToArray()) skipped.Remove(key);
        if (lastSupplied.Count > 1024) lastSupplied.Clear();
        scanMilliseconds = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - scanStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        return best;
    }

    private bool Valid(Job candidate, Coffin home) => candidate.Piece && candidate.View && candidate.View.IsValid()
        && (candidate.Accepted ? TaskClaims.Holds(this, candidate.Piece, work: true) : TaskClaims.Available(this, candidate.Piece, work: true))
        && candidate.Piece.IsPlacedByPlayer()
        && MaintenancePolicy.InRadius((candidate.Piece.transform.position - home.transform.position).sqrMagnitude, Plugin.Radius.Value)
        && Allowed(candidate.Piece.transform.position, home.Piece.GetCreator())
        && ((candidate.Wear && Plugin.Repair.Value && MaintenancePolicy.NeedsRepair(candidate.Wear!.GetHealthPercentage()) && HasRepairStation(candidate.Piece))
            || (candidate.Supply != null && NeedsSupply(candidate)));

    private bool NeedsSupply(Job candidate)
    {
        var target = candidate.Supply!;
        var needed = target.NeedsItem;
        if (target.Fuel && !needed) fuelRuns.Remove(SupplyKey(candidate));
        return Enabled(target) && needed && (!target.Fuel || HasCargo || target.LowFuel || fuelRuns.Contains(SupplyKey(candidate)));
    }

    internal bool HasRepairStation(Piece piece) => HasRepairStation(piece, transform.position);
    internal bool HasRepairStation(Piece piece, Vector3 position) => !piece.m_craftingStation
        || CraftingStation.HaveBuildStationInRange(piece.m_craftingStation.m_name, position);

    private static bool Enabled(SupplyTarget target) => target.Kind == SupplyTarget.SupplyKind.FireplaceFuel
        ? Plugin.Refuel.Value : Plugin.SupplyMachines.Value;
    private static string SupplyKey(Job job) => job.View.GetZDO().m_uid + ":" + job.Supply!.Kind;

    internal static bool Allowed(Vector3 point, long playerId)
    {
        // Evaluate permissions for the coffin's builder, including on a headless server.
        var wards = (List<PrivateArea>)WardList.GetValue(null);
        foreach (var ward in wards)
        {
            if (!ward || !ward.IsEnabled() || (ward.transform.position - point).sqrMagnitude > ward.m_radius * ward.m_radius) continue;
            var piece = ward.GetComponent<Piece>();
            if ((!piece || piece.GetCreator() != playerId) && !ward.IsPermitted(playerId)) return false;
        }
        return true;
    }

    private bool WalkTo(Vector3 point, float dt, Piece piece, bool repairing = false)
    {
        if (repairing ? WithinRepairReach(piece, point) : WithinWorkReach(piece, point))
        {
            StopNavigation();
            ai.StopMoving();
            return true;
        }
        if (repairing)
        {
            var homeObject = ZNetScene.instance.FindInstance(View.GetZDO().GetZDOID(HomeKey));
            var home = homeObject ? homeObject.GetComponent<Coffin>() : null;
            if (!home) return false;
            var result = repairApproach.Tick(this, ai, home!, piece, out var standing);
            if (result == RepairApproach.Result.Ready)
            {
                var offset = standing - transform.position; offset.y = 0;
                Navigate(standing, dt, .25f, repairApproach.Direct || offset.magnitude < 1.2f && RepairGeometry.ClearLastStep(this, standing));
            }
            else
            {
                ai.StopMoving();
                if (result == RepairApproach.Result.Failed) RetryRepairApproach();
            }
            return false;
        }
        var homeInstance = ZNetScene.instance.FindInstance(View.GetZDO().GetZDOID(HomeKey));
        var supplyHome = homeInstance ? homeInstance.GetComponent<Coffin>() : null;
        if (!supplyHome) return false;
        var supplyRoute = SupplyRoute(supplyHome!, piece, point, out var supplyStanding);
        if (supplyRoute == RepairApproach.Result.Ready)
        {
            var offset = supplyStanding - transform.position; offset.y = 0;
            Navigate(supplyStanding, dt, .25f, (piece.GetComponent<Coffin>() ? coffinApproach.Direct : supplyApproach.Direct)
                || offset.magnitude < 1.2f && RepairGeometry.ClearLastStep(this, supplyStanding));
        }
        else
        {
            ai.StopMoving();
            if (supplyRoute == RepairApproach.Result.Failed)
            {
                if (piece.GetComponent<Coffin>())
                {
                    if (!coffinRetries.TryAgain() && job != null) { repairRouteFailed = true; job.FailedSupply = true; }
                    coffinApproach.Retry();
                }
                else RetrySupplyApproach();
            }
        }
        return false;
    }

    private RepairApproach.Result SupplyRoute(Coffin home, Piece piece, Vector3 point, out Vector3 standing)
    {
        if (piece == home.Piece) return coffinApproach.Tick(this, ai, home, piece, out standing, repairing: false, interaction: point);
        if (supplyApproachTarget != piece)
        {
            supplyApproachTarget = piece; supplyApproach.Reset(); supplyRetries.Reset();
        }
        return supplyApproach.Tick(this, ai, home, piece, out standing, repairing: false, interaction: point);
    }

    private void RetrySupplyApproach()
    {
        routeProgress.Reset(Time.time);
        supplyLastFailure = supplyApproach.State;
        if (!supplyRetries.TryAgain() && job != null) { repairRouteFailed = true; job.FailedSupply = true; }
        supplyApproach.Retry();
    }

    internal void StopNavigation()
    {
        if (crowd.Bypassing && ai) ResetPath();
        crowd.Reset();
        navigation.Reset();
        ledges.Reset();
        recoveringRoute = false;
    }

    internal void Navigate(Vector3 point, float dt, float stoppingDistance, bool direct = false, Coffin? passage = null)
    {
        navigationGoal = point;
        if (!direct && !recoveringRoute) PrepareDoorPath(point);
        var completePath = ai.m_path.Count > 0 && (ai.m_lastFindPathTarget - point).sqrMagnitude < .25f
            && RepairApproachPolicy.EndpointMatches(new Vector2(ai.m_path[ai.m_path.Count - 1].x - point.x,
                ai.m_path[ai.m_path.Count - 1].z - point.z).sqrMagnitude, ai.m_path[ai.m_path.Count - 1].y - point.y);
        if (job?.Accepted == true && (direct || completePath))
        {
            var remaining = 0f; var previous = transform.position;
            if (!direct) foreach (var node in ai.m_path) { remaining += Vector3.Distance(previous, node); previous = node; }
            remaining += Vector3.Distance(previous, point);
            routeProgress.Observe(remaining, Time.time);
        }
        var doorBlocked = doors.TryBegin(this, ai, point);
        if (View.GetZDO().GetZDOID("BH_openDoor") != ZDOID.None) return;
        var feet = transform.position;
        if (!doorBlocked && !recoveringRoute && crowd.Tick(this, ai, point, dt,
                MovementPolicy.Run(pace, (point - feet).sqrMagnitude, passage), usePath: !direct))
        { navigation.Reset(); return; }
        if (recoveringRoute && (point - recoveryGoal).sqrMagnitude > 1f) StopNavigation();
        if (recoveringRoute)
        {
            var offset = recoveryPoint - feet;
            offset.y = 0;
            if (offset.magnitude <= .5f || Time.time >= recoveryUntil)
            {
                StopNavigation();
                ResetPath();
            }
            else
            {
                if (ClearRecoveryRoute(recoveryPoint, passage)) ai.MoveTowards(offset, false);
                else ai.MoveTo(dt, recoveryPoint, .5f, false);
                return;
            }
        }
        if (navigation.Advance(dt, feet.x, feet.z, point.x, point.y, point.z, Plugin.StuckTime.Value))
        {
            if (job?.Accepted == true && job.Wear)
            {
                RetryRepairApproach();
                return;
            }
            ResetPath();
            if (TryBackOff(point, passage))
            {
                recoveryGoal = point;
                recoveringRoute = true;
                recoveryUntil = Time.time + 4f;
                // Move away on this frame instead of waiting at the obstruction.
                Navigate(point, dt, stoppingDistance, direct, passage);
                return;
            }
        }
        if (doorBlocked) { ai.StopMoving(); return; }
        if (ledges.Tick(this, ai, point, dt)) navigation.Reset();
        var run = MovementPolicy.Run(pace, (point - feet).sqrMagnitude, passage || recoveringRoute);
        if (direct)
        {
            var direction = point - feet; direction.y = 0;
            ai.MoveTowards(direction, run);
        }
        else ai.MoveTo(dt, point, stoppingDistance, run);
    }

    internal bool FindWalkPath(Coffin home, Vector3 from, Vector3 goal, List<Vector3> path)
        => doorRoutes.TryPath(this, ai, home, from, goal, path);

    internal bool CanIdleVisit(Piece piece) => idle.Available(piece);
    internal bool CanIdleVisit(ZNetView view) => idle.Available(view);
    internal void PauseToStand() => standUntil = Mathf.Max(standUntil, Time.time + .8f);
    internal void StepToward(Vector3 point, float delta) => ledges.Tick(this, ai, point, delta);
    internal bool CrowdStep(Vector3 point, float delta, bool run) => crowd.Tick(this, ai, point, delta, run, false, false);

    internal bool CanIdleApproach(Coffin home, Vector3 point)
    {
        point += Vector3.up * .03f;
        return RepairGeometry.Fits(this, point) && FindWalkPath(home, transform.position, point, idlePath);
    }

    private void PrepareDoorPath(Vector3 goal)
    {
        if (!Plugin.UseDoors.Value || (Time.time < nextDoorPath && (goal - doorPathGoal).sqrMagnitude < 1f)) return;
        nextDoorPath = Time.time + 2f; doorPathGoal = goal;
        if (ai.m_path.Count > 0 && (ai.m_lastFindPathTarget - goal).sqrMagnitude < 1f)
        {
            var end = ai.m_path[ai.m_path.Count - 1] - goal;
            if (RepairApproachPolicy.EndpointMatches(end.x * end.x + end.z * end.z, end.y))
            { ai.m_lastFindPathTime = Time.time; return; }
        }
        var homeObject = ZNetScene.instance.FindInstance(View.GetZDO().GetZDOID(HomeKey));
        var home = homeObject ? homeObject.GetComponent<Coffin>() : null;
        if (!home || !home!.View.IsValid() || !FindWalkPath(home, transform.position, goal, doorPath)) return;
        ai.m_path.Clear(); ai.m_path.AddRange(doorPath);
        ai.m_lastFindPathTarget = goal; ai.m_lastFindPathTime = Time.time; ai.m_lastFindPathResult = true;
    }

    private void ResetPath()
    {
        // BaseAI otherwise reuses a failed route to the same point for five seconds.
        ai.m_lastFindPathTime = -100f;
        ai.m_path.Clear();
    }

    private bool TryBackOff(Vector3 goal, Coffin? passage)
    {
        var feet = transform.position;
        var away = passage ? passage!.transform.forward : feet - goal;
        away.y = 0;
        if (away.sqrMagnitude < .01f) away = -transform.forward;
        away.Normalize();
        var alternate = (++recoveryAttempts % 2 == 0 ? -1f : 1f);
        foreach (var angle in new[] { 30f * alternate, -45f * alternate, 80f * alternate, -95f * alternate, 0f })
        {
            var candidate = feet + Quaternion.Euler(0, angle, 0) * away * 2f;
            if (!RecoveryFloor(candidate, feet.y, out candidate)) continue;
            var middle = (feet + candidate) * .5f;
            if (!RecoveryFloor(middle, feet.y, out _)) continue;
            if (!ClearRecoveryRoute(candidate, passage) && !ai.HavePath(candidate)) continue;
            recoveryPoint = candidate;
            return true;
        }
        return false;
    }

    private static bool RecoveryFloor(Vector3 point, float currentY, out Vector3 floor)
    {
        var solids = LayerMask.GetMask("piece", "terrain", "static_solid");
        if (Physics.Raycast(point + Vector3.up * .8f, Vector3.down, out var hit, 1.6f, solids, QueryTriggerInteraction.Ignore)
            && hit.normal.y >= .65f && hit.point.y - currentY <= .45f && currentY - hit.point.y <= .75f)
        {
            floor = hit.point;
            return true;
        }
        floor = default;
        return false;
    }

    private bool ClearRecoveryRoute(Vector3 point, Coffin? passage)
    {
        var direction = point - transform.position;
        var solids = LayerMask.GetMask("piece", "terrain", "static_solid");
        foreach (var hit in Physics.SphereCastAll(transform.position + Vector3.up * .75f, .25f,
                     direction.normalized, direction.magnitude, solids, QueryTriggerInteraction.Ignore))
            if (!passage || hit.collider.GetComponentInParent<Coffin>() != passage) return false;
        return true;
    }

    private Vector3 WorkPoint(Piece piece)
    {
        var colliders = piece.GetComponentsInChildren<Collider>();
        var point = piece.transform.position;
        var distance = (point - transform.position).sqrMagnitude;
        foreach (var collider in colliders)
        {
            if (!collider.enabled || collider.isTrigger) continue;
            var candidate = collider.ClosestPoint(transform.position + Vector3.up);
            var d = (candidate - transform.position).sqrMagnitude;
            if (d < distance) { point = candidate; distance = d; }
        }
        return point;
    }

    private Vector3 RepairPoint(Piece piece) => RepairGeometry.Aim(piece, character.GetEyePoint());

    private bool WithinRepairReach(Piece piece, Vector3 point)
    {
        var eye = character.GetEyePoint();
        if (!MaintenancePolicy.InRepairReach((point - eye).sqrMagnitude, Plugin.RepairReach)) return false;
        return !Physics.Linecast(eye, point, out var hit, RepairGeometry.SightMask, QueryTriggerInteraction.Ignore)
            || hit.collider.GetComponentInParent<Piece>() == piece;
    }

    internal bool CanReach(Piece piece, Vector3 point)
    {
        if (Mathf.Abs(point.y - transform.position.y) > 2.8f) return false;
        if (!Physics.Linecast(transform.position + Vector3.up, point, out var hit, LayerMask.GetMask("piece", "terrain", "static_solid"))) return true;
        return hit.collider.GetComponentInParent<Piece>() == piece;
    }

    private bool WithinWorkReach(Piece piece, Vector3 point) => WithinSupplyReach(piece, point, transform.position);

    internal float SupplyReach(Piece piece) => SupplyInteraction.Reach(piece,
        job != null && job.Piece == piece ? job.Supply?.Port : null, Plugin.InteractionReach);

    internal bool WithinSupplyReach(Piece piece, Vector3 point, Vector3 feet, float margin = 0)
    {
        var eye = feet + character.GetEyePoint() - transform.position;
        var port = job != null && job.Piece == piece ? job.Supply?.Port : null;
        return SupplyInteraction.Visible(piece, port, transform, eye, Plugin.InteractionReach - margin);
    }

    private void PickUpSupply(Coffin home, SupplyTarget supply)
    {
        if (!CanTransfer(home) || HasCargo) return;
        if (!home.View.IsOwner()) home.View.ClaimOwnership();
        if (!home.View.IsOwner()) return;
        RefreshChest.Invoke(home.Chest, null);
        if (!CanTransfer(home) || !home.View.IsOwner() || !supply.NeedsItem) return;
        var inventory = home.Chest.GetInventory();
        var item = inventory.GetAllItems().FirstOrDefault(supply.Matches);
        if (item == null) { CancelJob(); return; }
        if (cargo.MoveItemToThis(inventory, item, 1, 0, 0))
        {
            SaveCargo();
            home.HoldDoor();
            ai.LookAt(home.transform.position);
            animations.Interact();
            nextAction = Time.time + 0.55f;
            jobStarted = Time.time; // Give the outbound walk its own timeout after collection.
            routeProgress.Reset(Time.time);
        }
        else CancelJob();
    }

    private void ReturnCargo(Coffin home)
    {
        if (!CanTransfer(home)) return;
        if (!home.View.IsOwner()) home.View.ClaimOwnership();
        if (!home.View.IsOwner()) return;
        RefreshChest.Invoke(home.Chest, null);
        if (!CanTransfer(home) || !home.View.IsOwner()) return;
        var item = cargo.GetAllItems().FirstOrDefault();
        if (item == null) return;
        if (!home.Chest.GetInventory().CanAddItem(item)) { DropCargo(); return; }
        home.Chest.GetInventory().MoveItemToThis(cargo, item);
        SaveCargo();
        home.HoldDoor();
        ai.LookAt(home.transform.position);
        animations.Interact();
        nextAction = Time.time + 0.55f;
    }

    private bool CanTransfer(Coffin home) => View && View.IsValid() && View.IsOwner() && !character.IsDead()
        && home && home.View && home.View.IsValid() && !home.Chest.IsInUse()
        && HomeIdentity.IsPair(home.View.GetZDO(), View.GetZDO());

    private void CancelJob(bool preserveIdle = false, bool preserveAudience = false, bool defer = true)
    {
        if (!preserveAudience) EndAudience();
        if (!preserveIdle) idle.Cancel(this);
        // Chained repairs can be walking with the hammer drawn and no active
        // animation phase. Dismissal, invalid targets, and timeouts still stow it.
        if (animations.HammerDrawn) animations.SetHammer(false);
        phase = WorkPhase.None;
        if (defer) SkipCurrentJob();
        else if (job?.Accepted == true && job.Piece) TaskClaims.Release(this, job.Piece);
        job = null;
        ResetRepairRoute();
        if (!preserveIdle) ai.StopMoving();
    }

    private void ResetRepairRoute()
    {
        routeProgress.Reset();
        repairRetries.Reset();
        repairApproach.Reset();
        supplyApproach.Reset(); supplyRetries.Reset(); supplyApproachTarget = null;
        coffinApproach.Reset(); coffinRetries.Reset();
        repairRouteFailed = false;
    }

    private void RetryRepairApproach()
    {
        routeProgress.Reset(Time.time);
        if (!repairRetries.TryAgain()) repairRouteFailed = true;
        else jobStarted = Time.time;
        repairApproach.Retry();
        if (job?.Accepted == true)
        {
            TaskClaims.Release(this, job.Piece);
            job.Accepted = false;
            StopNavigation(); ResetPath(); ai.StopMoving();
        }
    }

    internal void DoorApproachFailed()
    {
        if (job?.Accepted == true && job.Wear) repairRouteFailed = true;
        else if (job?.Accepted == true) { repairRouteFailed = true; job.FailedSupply = true; }
    }

    internal void DoorTraversalCompleted() => routeProgress.Reset(Time.time);

    private void SkipCurrentJob()
    {
        if (job?.Wear && (repairRouteFailed || JobTimedOut))
        {
            // Failed repairs cannot keep choosing other unreachable repairs
            // indefinitely while a ready machine has matching supplies.
            repairSearchAfter = Time.time + Mathf.Max(5f, Plugin.ScanInterval.Value);
            nextScan = Time.time;
        }
        if (job?.Accepted == true && job.Piece) TaskClaims.Release(this, job.Piece);
        if (job != null && job.View && job.View.IsValid())
            skipped[job.View.GetZDO().m_uid] = Time.time + Mathf.Max(job.FailedSupply
                ? supplyFailures.Failed(job.View.GetZDO().m_uid.ToString()) : repairRouteFailed ? 60f : 10f, Plugin.ScanInterval.Value * 2f);
    }

    internal MaidActivity ReadActivity()
    {
        var data = View.GetZDO();
        var state = new MaidActivity { id = data.m_uid.ToString(), name = data.GetString("TamedName", "Bonehilda"),
            waitingReason = View.IsOwner() ? waitingReason : "remote owner; local queue and scan counters are not authoritative",
            scanAgeSeconds = scanAt < 0 ? -1 : Time.time - scanAt,
            scanPieces = scanPieces, scanDeferred = scanDeferred, scanReserved = scanReserved,
            scanRestricted = scanRestricted, scanMissingStation = scanMissingStation, scanNoSupply = scanNoSupply, scanMilliseconds = scanMilliseconds,
            localOwner = View.IsOwner(), stars = character.GetLevel() - 1, position = transform.position, phase = phase.ToString(),
            alerted = ai.IsAlerted(), hasCargo = HasCargo, cargo = string.Join(", ", cargo.GetAllItems().Select(i => Utils.GetPrefabName(i.m_dropPrefab) + " x" + i.m_stack)),
            activity = audienceActive ? "Odin audience" : data.GetBool(ReturningKey) ? "returning" : data.GetBool(ExitingKey) ? "exiting" : job == null ? HasCargo ? "returning cargo" : "idle"
                : !job.Accepted ? job.Wear ? "idle / checking repair" : "idle / checking supply" : job.Wear ? "repair" : "supply",
            movementPace = pace.ToString(), workAccepted = job?.Accepted == true,
            jobAge = job == null ? 0 : Time.time - jobStarted, pathNodes = ai.m_path.Count, repairRetries = repairRetries.Count, skippedJobs = skipped.Count,
            navigationGoal = navigationGoal, recovering = recoveringRoute, recoveryPoint = recoveryPoint,
            idle = audienceActive ? "Odin: " + odinAudience.Describe : idle.Describe,
            door = doors.Describe(this),
            doorBlockedReason = doors.BlockedReason, doorPlan = doorRoutes.Describe,
            loadedDoors = MaidDoorWatch.Loaded.Count, doorCandidates = doorRoutes.Candidates,
            doorRejectedThreshold = doorRoutes.RejectedThreshold, doorRejectedApproach = doorRoutes.RejectedApproach,
            doorsOpened = data.GetInt("BH_doorsOpened"), doorsClosed = data.GetInt("BH_doorsClosed"),
            reservation = TaskClaims.Describe(this),
            repairApproach = repairApproach.State, repairStandingPoint = repairApproach.Position,
            repairSightPoint = repairApproach.SightPoint, repairProbes = repairApproach.Probes,
            eyePosition = character.GetEyePoint(), repairReach = Plugin.RepairReach,
            repairRejectedSpace = repairApproach.RejectedSpace, repairRejectedSight = repairApproach.RejectedSight,
            repairRejectedPath = repairApproach.RejectedPath,
            supplyApproach = supplyApproach.State, supplyStandingPoint = supplyApproach.Position, supplyRetries = supplyRetries.Count,
            coffinApproach = coffinApproach.State, coffinStandingPoint = coffinApproach.Position, coffinRetries = coffinRetries.Count,
            supplyLastFailure = supplyLastFailure, checkingPickupRoute = job?.PickupRouteStarted == true && !HasCargo,
            supplyEffectiveReach = job?.Supply != null ? SupplyReach(job.Piece) : Plugin.InteractionReach,
            supplyProbes = supplyApproach.Probes, supplyRejectedSpace = supplyApproach.RejectedSpace,
            supplyRejectedSight = supplyApproach.RejectedSight, supplyRejectedPath = supplyApproach.RejectedPath,
            repairSearchDelay = Mathf.Max(0, repairSearchAfter - Time.time),
            deliveries = data.GetInt("BH_deliveries"), lastDeliveredItem = data.GetString("BH_lastDeliveredItem"),
            lastDeliveryTarget = data.GetZDOID("BH_lastDeliveryTarget").ToString(),
            interactionReach = Plugin.InteractionReach,
            animatorClips = string.Join(", ", animations.GetComponentInChildren<Animator>().GetCurrentAnimatorClipInfo(0).Select(c => c.clip.name)),
            dustingPose = GetComponent<FeatherDuster>().IsPosed, seated = GetComponent<MaidSeating>().Attached,
            stepJumps = data.GetInt("BH_stepJumps"),
            crowdBypasses = crowd.Bypasses, shooRequests = crowd.Requests, crowdBlockedSeconds = crowd.BlockedSeconds, crowdState = crowd.State,
            lastShooTame = crowd.LastShooTame, lastShooOutcome = crowd.LastShooOutcome, lastShooAge = crowd.LastShooAge,
            walkSteps = data.GetInt("BH_walkSteps"), smoothStepping = Stepping,
            groundResting = idle.GroundResting,
            idleShelterLevel = IdleShelter.Tier(transform.position),
            homePosition = data.GetVec3("BH_homePosition", transform.position), actionDelay = Mathf.Max(0, nextAction - Time.time),
            idleDelay = Mathf.Max(0, (float)((data.GetLong(IdleActivities.NextVisitKey) - ZNet.instance.GetTime().Ticks) / (double)TimeSpan.TicksPerSecond)) };
        var homeObject = ZNetScene.instance.FindInstance(data.GetZDOID(HomeKey));
        var home = homeObject ? homeObject.GetComponent<Coffin>() : null;
        state.homeLoaded = home;
        state.chestInUse = home && home!.Chest.IsInUse();
        if (View.IsOwner() && state.waitingReason.Length == 0)
            state.waitingReason = state.chestInUse ? "player using coffin; transfers paused" : job != null && !job.Accepted
                ? "checking target sightline, route, and reservation" : Time.time < nextAction ? "action/animation cooldown"
                : job == null && HasCargo ? "finding a consumer or returning carried supplies" : job == null ? "no selected work; see latest scan counters" : "";
        if (home && View.IsOwner()) state.coffinStock = string.Join(", ", home!.Chest.GetInventory().GetAllItems()
            .Select(item => (item.m_dropPrefab ? Utils.GetPrefabName(item.m_dropPrefab) : item.m_shared.m_name) + " x" + item.m_stack));
        if (job != null && job.Piece)
        {
            if (job.Supply?.Fuel == true)
            {
                state.fuelFraction = job.Supply.FuelFraction; state.fuelSeconds = job.Supply.FuelSeconds;
                state.fuelRun = fuelRuns.Contains(SupplyKey(job));
            }
            state.target = Utils.GetPrefabName(job.Piece.gameObject);
            state.targetId = job.View && job.View.IsValid() ? job.View.GetZDO().m_uid.ToString() : "unloaded";
            state.targetPosition = job.Piece.transform.position;
            state.targetDistance = Vector3.Distance(transform.position, state.targetPosition);
            state.workPoint = job.Wear ? RepairPoint(job.Piece) : job.Supply?.Port ? job.Supply!.Port!.position : WorkPoint(job.Piece);
            state.interactionDistance = Vector3.Distance(character.GetEyePoint(), state.workPoint);
            state.inReach = job.Wear ? WithinRepairReach(job.Piece, state.workPoint) : WithinWorkReach(job.Piece, state.workPoint);
            state.station = job.Piece.m_craftingStation ? job.Piece.m_craftingStation.m_name : "none";
            state.hasStation = HasRepairStation(job.Piece);
            state.targetNeedsItem = job.Supply != null && job.Supply.NeedsItem;
        }
        return state;
    }

    private void LoadCargo()
    {
        var serialized = View.GetZDO().GetString(CargoKey, "");
        if (serialized == loadedCargo) return;
        cargo.RemoveAll();
        if (serialized.Length > 0) cargo.Load(new ZPackage(serialized));
        loadedCargo = serialized;
    }

    private void SaveCargo()
    {
        var package = new ZPackage();
        cargo.Save(package);
        loadedCargo = package.GetBase64();
        View.GetZDO().Set(CargoKey, loadedCargo);
    }

    private void DropCargo()
    {
        if (!View || !View.IsValid() || !View.IsOwner()) return;
        LoadCargo();
        foreach (var item in cargo.GetAllItems().ToArray()) ItemDrop.DropItem(item, item.m_stack, transform.position + Vector3.up, Quaternion.identity);
        cargo.RemoveAll();
        SaveCargo();
    }

    internal bool Retire()
    {
        if (retiring || !View.IsValid()) return false;
        if (!View.IsOwner()) View.ClaimOwnership();
        if (!View.IsOwner()) return false;
        retiring = true;
        PrepareDeparture();
        ZNetScene.instance.Destroy(gameObject);
        return true;
    }

    internal void PrepareDeparture()
    {
        if (!View || !View.IsValid() || !View.IsOwner()) return;
        TaskClaims.Release(this); DropCargo(); SkeletonDeparture.Play(this);
    }
}

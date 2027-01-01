using System.Numerics;
using System.Text;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.FirstAid;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace Rescuer;

// One simulation side for each clan
sealed class RescueClans(Func<RescueSystem> make) : PerClan<(IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn)>(make), IModSaveData, IPausedCommandHandler
{
    protected override object Send(List<(int Clan, (IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn) View)> all) => Coop<(IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn)>.Send(all);
}

// Looks who's down, sends a rescuer for the one closest to dying, and keeps the rescuers away from enemies
sealed class RescueSystem(PopulationSystem? population, string folder) : IModSaveData, IClanBrain<(IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn)>
{
    const float Metre = 10;
    const int Second = 30, StageLimit = 100 * Second, Rest = 60 * Second;      // the longest one step may take, and how long someone they couldn't help is skipped
    const int Stuck = 10 * Second;
    const float BedRange = 8000;    // how far away a bed can be. The game itself only looks 395 metres around them
    const int AfterBell = 3 * Second;
    const CharacterOrders Switches = CharacterOrders.AllJobsOff | CharacterOrders.Passive;

    // Who's a rescuer and what they're doing, by lasting id
    internal static volatile IReadOnlyDictionary<ulong, string> Published = new Dictionary<ulong, string>();

    enum Step { None, Wait, BackOff, Aid, Lift, Carry }

    sealed class Rescuer
    {
        public Step Step;
        public CharacterId Patient = CharacterId.None;
        public long Since;              // when this step began
        public long GivenAt;
        public Vector3 Stood;           // where they last stood still, and since when
        public long StoodAt;
        public (TaskType Row, CharacterId Target, Vector3 Point)? Given;
        public CharacterOrders? Before; // their switches before the rescue, while the mod has them switched
        public bool FromBell;           // those were the alarm bell's switches, not their own
        public Walker? Fetch;           // on the way to a chest for a first aid kit
        public string? Chest;
        public long NextFetch;
        public string Doing = "On";
    }

    readonly record struct Body(int Slot, CharacterId Id, CharacterCold Cold, Vector3 At, bool Down, bool Aid, float Left);

    readonly SortedDictionary<ulong, Rescuer> _rescuers = [];
    readonly Dictionary<CharacterId, long> _skip = [];      // people nobody could help, until this tick
    readonly HashSet<CharacterId> _noBed = [], _unreached = [];     // who the player has been told about
    long _belled = long.MinValue / 2;

    public (IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn) Shown => (Published, Walker.OnTheirOwn);

    object IClanBrain<(IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn)>.Blank => ((IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn))(new Dictionary<ulong, string>(), new HashSet<CharacterId>());

    object IClanBrain<(IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn)>.Screen
    {
        get => Shown;
        set => Put(((IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn))value);
    }

    // On a player's side of a shared game
    internal static void Receive(WorldSnapshot snapshot) => Coop<(IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn)>.Receive(snapshot, Put);

    static void Put((IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn) got) => (Published, Walker.OnTheirOwn) = got;

    public void Ready(World world, bool fromSave)
    {
        if (!fromSave) _rescuers.Clear();
        _skip.Clear();
        _noBed.Clear();
        _unreached.Clear();
        _belled = long.MinValue / 2;
        Publish();
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var command in commands)
            if (command is RescuerCommand set) Set(world, set.Who, set.On);
    }

    void Set(World world, CharacterId who, bool on)
    {
        if (!world.Characters.TryResolveNext(who, out int slot) || Clan.Ours(world, slot) is not { IsPlayer: true } cold || SquadRegistry(cold) || !Walker.Led(world, cold)) return;
        ulong id = world.LastingIds.GetOrGive(who).Value;
        if (on) _rescuers.TryAdd(id, new Rescuer());
        else if (_rescuers.Remove(id, out var gone)) Release(world, slot, cold, gone);
        Publish();
    }

    static bool SquadRegistry(CharacterCold cold) => Meitou.Simulation.Factions.SquadRegistry.IsAnimal(cold);

    public void SlowWorld(World world)
    {
        if (world.Tick % 60 == 0) Walker.Note(world);
        Test(world);
        if (Walker.Alarm) _belled = world.Tick;
        if (world.Tick % Walker.StepTicks != 0 || _rescuers.Count == 0) return;

        var team = new List<(int Slot, CharacterId Id, CharacterCold Cold, Vector3 At, Rescuer Who)>();
        foreach (var p in Walker.People(world))
            if (_rescuers.TryGetValue(world.LastingIds.GetOrGive(p.Id).Value, out var who)) team.Add((p.Slot, p.Id, p.Cold, p.At, who));
        var hurt = Hurt(world);
        var enemies = Enemies(world, team.ConvertAll(t => (t.Slot, t.Cold, t.At)), hurt);

        // The bell has stopped and put its switches back. What's left of them are their own
        if (!Walker.Alarm)
            foreach (var t in team)
                if (t.Who is { FromBell: true, Before: { } bell }) (t.Who.Before, t.Who.FromBell) = (t.Cold.Orders & bell, false);

        foreach (var t in team) Look(world, t.Slot, t.Id, t.Cold, t.At, t.Who, team.Select(o => o.Who).Where(o => o != t.Who), hurt, enemies);
        if (world.Tick % 300 == 0)
            foreach (var h in hurt)
                Log(world, $"hurt {h.Cold.Name} down {h.Down} aid {h.Aid} left {h.Left:0} by {h.Cold.CarriedBy} skip {_skip.GetValueOrDefault(h.Id)} at {h.At}; {string.Join(", ", team.Select(t => $"{t.Cold.Name} {t.Who.Step} {t.Who.Patient}"))}; {enemies.Count} enemies");
        // Who's next: the worst one goes to the closest rescuer who's free
        foreach (var body in hurt.OrderByDescending(b => b.Down).ThenBy(b => b.Left))
        {
            if (!body.Down && !body.Aid || !body.Cold.CarriedBy.IsNone) continue;      // on somebody's shoulder already
            if (team.Exists(t => t.Who.Patient == body.Id) || _skip.GetValueOrDefault(body.Id, long.MinValue) > world.Tick) continue;
            float reach = RescuerMod.Settings.Range * Metre;
            int best = -1;
            for (int i = 0; i < team.Count; i++)
            {
                var t = team[i];
                if (t.Who.Step != Step.None || !Able(t.Cold) || !t.Cold.Carrying.IsNone || !Mine(world, t.Cold, t.Who, orNothing: true) || Walker.Flat(t.At, body.At) > reach) continue;
                if (!(body.Down && CanLift(t.Cold)) && !(body.Aid && CanAid(t.Cold) && HasKit(t.Cold, body.Cold))) continue;
                if (!body.Down && (t.Cold.InCombat || enemies.Exists(e => Walker.Flat(e, t.At) < 2 * Safe))) continue;
                if (body.Id == t.Id && body.Down) continue;
                if (best < 0 || Walker.Flat(t.At, body.At) < Walker.Flat(team[best].At, body.At)) best = i;
            }
            if (best < 0) continue;
            var (slot, id, cold, at, chosen) = team[best];
            chosen.Fetch?.Stop(world, slot, cold);
            (chosen.Patient, chosen.Fetch) = (body.Id, null);
            Go(world, chosen, Step.Wait);
            Look(world, slot, id, cold, at, chosen, team.Select(o => o.Who).Where(o => o != chosen), hurt, enemies);
        }
        if (RescuerMod.Settings.Fetch)
            foreach (var t in team)
                if (t.Who.Step != Step.None) continue;
                else if (enemies.Count == 0) FetchKit(world, t.Slot, t.Cold, t.At, t.Who);
                else if (t.Who.Fetch is { } walk)
                {
                    walk.Stop(world, t.Slot, t.Cold);
                    t.Who.Fetch = null;
                }
        if (world.Tick % (10 * Second) == 0)
        {
            foreach (var (id, until) in _skip.ToList()) if (until < world.Tick) _skip.Remove(id);
            _noBed.RemoveWhere(id => !hurt.Exists(h => h.Id == id));
            _unreached.RemoveWhere(id => !hurt.Exists(h => h.Id == id));
        }
        Publish();
    }

    static float Safe => RescuerMod.Settings.Safe * Metre;

    static bool Able(CharacterCold cold) => cold.Medical is { Incapacitated: false, Crawling: false } && cold.InSomething == HeldState.None && cold.CarriedBy.IsNone;

    // It takes the left arm to carry someone, and any arm to bandage them
    static bool CanLift(CharacterCold cold) => cold.Medical is { } med && CarrySystem.LeftArmUsable(med);

    static bool CanAid(CharacterCold cold) => cold.Medical is { } med && (med.ArmWorks(left: true) || med.ArmWorks(left: false));

    // ---- Who needs help, and who's dangerous

    List<Body> Hurt(World world)
    {
        var table = world.Characters;
        var hurt = new List<Body>();
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (Clan.Ours(world, slot) is not { IsPlayer: true, DiedTick: < 0, IsImprisoned: false, Race: not null, Medical: { Dead: false } med } cold || cold.Faction != Clan.Faction) continue;
            bool bed = cold.InSomething == HeldState.Bed;
            bool down = (med.Incapacitated || med.Crawling) && !bed;
            bool aid = Need(world, cold) > MedicalState.AidNeedFloor;
            bool carried = !cold.CarriedBy.IsNone;
            if (down || aid && (bed || RescuerMod.Settings.Walking && !cold.InCombat) || carried) hurt.Add(new Body(slot, table.IdOf(slot), cold, table.Next[slot].Position, down, aid, Left(med)));
        }
        return hurt;
    }

    static float Need(World world, CharacterCold cold) => cold is { Race: { } race, Medical: { } med }
        ? race.IsRobot ? med.FirstAidNeed(race, true, MathF.Max(MedicalState.BloodCapacity(race, cold.Stats?.Strength ?? 50, med.HasStatsObject, med.ScaleK, med.ScaleZ), 1), med.ExtraBloodLoss)
            : FirstAidSystem.OrganicAidNeed(world, cold)
        : 0;

    // How long someone has left, roughly. Only good for telling who's worse off
    static float Left(MedicalState med)
    {
        float blood = med.Bleeding > 0 ? (med.Blood + 100) / med.Bleeding : 10000;
        float part = 10000;
        foreach (var p in med.Parts)
            if (p.IsVital && p.Flesh + p.Bandage < 0) part = MathF.Min(part, MathF.Max(p.Flesh + 100, 0) * 10);
        return MathF.Min(MathF.Max(blood, 0), part);
    }

    // Everyone on their feet who'd attack your people, near a rescuer or someone hurt
    List<Vector3> Enemies(World world, List<(int Slot, CharacterCold Cold, Vector3 At)> team, List<Body> hurt)
    {
        var found = new List<Vector3>();
        if (team.Count == 0) return found;
        var spots = team.Select(t => t.At).Concat(hurt.Select(h => h.At)).ToList();
        var (me, my, _) = team[0];
        var relations = population?.Data?.Relations;
        var memory = world.SystemOf<DialogueSystem>()?.Memory;
        var table = world.Characters;
        float near = 3 * Safe + 500;
        for (int slot = 0; slot < table.HighWater; slot++)
        {
            if (table.Cold(slot) is not { IsPlayer: false, DiedTick: < 0, IsImprisoned: false, Medical: { Incapacitated: false } } cold || !cold.CarriedBy.IsNone) continue;
            var at = table.Next[slot].Position;
            if (!spots.Exists(s => Walker.Flat(s, at) < near)) continue;
            if (CharacterFacts.RegardsEnemy(world, memory, relations, slot, cold, me, my, disguise: true) || CharacterFacts.RegardsEnemy(world, memory, relations, me, my, slot, cold, disguise: true)) found.Add(at);
        }
        return found;
    }

    // ---- One rescuer

    void Go(World world, Rescuer who, Step step)
    {
        if (who.Step != step) Log(world, $"{step} {who.Patient}");
        (who.Step, who.Since) = (step, world.Tick);
    }

    // Whether what they're ordered to do is the mod's. An order from the player goes first, except that the alarm bell's orders don't
    static bool Mine(World world, CharacterCold cold, Rescuer who, bool orNothing = false)
    {
        if (cold.OrderQueue.Front is not { } order) return orNothing && !Walker.Ordered(cold);
        if (Walker.Walked(cold)) return true;       // a walk of one of my mods can wait
        if (who.Given is { } given && order.Row == given.Row && order.Target == given.Target && (given.Row != TaskType.MoveCusOrdered || Vector3.Distance(order.Point, given.Point) < 1)) return true;
        return Walker.Alarm && order.Row is TaskType.MoveCusOrdered or TaskType.UseTurret;
    }

    void Order(World world, CharacterId id, CharacterCold cold, Rescuer who, TaskType row, CharacterId? target = null, Vector3 point = default, Fixture? bed = null)
    {
        if (cold.OrderQueue.Front is not null && who.Given is { } was && was.Row == row && was.Target == (target ?? CharacterId.None) && Mine(world, cold, who)
            && (row != TaskType.MoveCusOrdered || Walker.Flat(was.Point, point) < 100)) return;
        if (who.Given is { } last && last.Row == row && last.Target == (target ?? CharacterId.None) && row != TaskType.MoveCusOrdered && world.Tick - who.GivenAt < Second) return;     // not again and again when it's refused
        (who.Given, who.GivenAt) = ((row, target ?? CharacterId.None, point), world.Tick);
        if (bed is not null && world.Characters.TryResolveNext(id, out int slot))
            PlayerOrders.Give(world, slot, new OrderEntry(row, world.SystemOf<BedSystem>()!) { Site = bed.Id }, queued: false, show: false);
        else world.GiveOrder(id, row, target: target, point: point);
    }

    // The bed the game would pick, or else the nearest free one of yours further away
    static Fixture? BedFor(World world, int slot, int body, Vector3 at)
    {
        if (world.SystemOf<BedSystem>() is not { } beds || world.Characters.Cold(slot) is not { } cold) return null;
        return beds.FindForCarrier(world, slot, body) ?? world.Fixtures.All
            .Where(f => f.Kind == FixtureKind.Bed && f.Bed.Function == TownBuildings.BedFunction && f.Occupants.Count == 0 && f.Owner == cold.Faction
                && !beds.Trips.Any(t => t.Bed == f.Id && t.Character != world.Characters.IdOf(slot)) && Walker.Flat(at, f.Position) < BedRange)
            .OrderBy(f => Walker.Flat(at, f.Position)).ThenBy(f => f.Id, StringComparer.Ordinal).FirstOrDefault();
    }

    void Look(World world, int slot, CharacterId id, CharacterCold cold, Vector3 at, Rescuer who, IEnumerable<Rescuer> others, List<Body> hurt, List<Vector3> enemies)
    {
        // A save from the middle of a rescue: they still have someone on their shoulder
        if (who is { Step: Step.None, Before: not null } && !cold.Carrying.IsNone && Able(cold) && Mine(world, cold, who, orNothing: true) && hurt.Exists(h => h.Id == cold.Carrying))
        {
            who.Patient = cold.Carrying;
            Go(world, who, Step.Carry);
        }
        if (who.Step == Step.None)
        {
            // Nobody to rescue: they do their normal work, and stand back while there's an enemy around
            if (!enemies.Exists(e => Walker.Flat(e, at) < (who.Before is null ? 1.5f : 3) * Safe))
            {
                if (who.Before is not null) Release(world, slot, cold, who);
                return;
            }
        }
        if (cold.Medical is { Incapacitated: true } || !cold.CarriedBy.IsNone || cold.InSomething != HeldState.None)
        {
            (who.Patient, who.Given) = (CharacterId.None, null);
            Release(world, slot, cold, who);
            return;
        }
        if (cold.OrderQueue.Front is not null && !Mine(world, cold, who))
        {
            // The player wants something else from them. That goes first
            Log(world, $"other order {cold.OrderQueue.Front.Row}, mine was {who.Given}");
            who.Patient = CharacterId.None;
            Release(world, slot, cold, who);
            return;
        }
        bool carrying = !cold.Carrying.IsNone;
        int found = hurt.FindIndex(h => h.Id == who.Patient);
        if (who.Step != Step.None && who.Step != Step.Carry && (found < 0 || !hurt[found].Cold.CarriedBy.IsNone && cold.Carrying != who.Patient))
        {
            Finish(world, slot, cold, who);
            return;
        }
        if (world.Tick - who.Since > StageLimit && who.Step is Step.Aid or Step.Lift)
        {
            _skip[who.Patient] = world.Tick + Rest;
            if (carrying) { Go(world, who, Step.Carry); return; }
            Finish(world, slot, cold, who);
            return;
        }

        if (Walker.Flat(who.Stood, at) > 15) (who.Stood, who.StoodAt) = (at, world.Tick);
        if (who.Step is Step.Aid or Step.Lift && world.Tick - Math.Max(who.StoodAt, who.Since) > Stuck && Walker.Flat(at, hurt[found].At) > 60)
        {
            // On a cliff or behind a closed gate: no way there
            if (_unreached.Add(who.Patient)) Clan.Post(world, $"Rescuer: {cold.Name} can't get to {hurt[found].Cold.Name}.");
            _skip[who.Patient] = world.Tick + Rest;
            Finish(world, slot, cold, who);
            return;
        }
        Switch(world, cold, who);
        // Once they run they put some more room in between, so they don't turn around right away
        bool close = enemies.Exists(e => Walker.Flat(e, at) < (who.Step == Step.BackOff ? 1.4f : 1) * Safe);
        if (carrying)
        {
            // Getting them away from here is the best thing to do, also with an enemy behind
            if (who.Step != Step.Carry) Go(world, who, Step.Carry);
            var bed = world.Characters.TryResolveNext(cold.Carrying, out int load) ? BedFor(world, slot, load, at) : null;
            if (bed is null)
            {
                NoBed(world, cold.Carrying, world.Characters.TryResolveNext(cold.Carrying, out int held) && world.Characters.Cold(held) is { } hurtOne ? hurtOne : cold);
                if (close) Away(world, id, cold, at, who, enemies);
                else if (cold.OrderQueue.Front is null || Mine(world, cold, who)) Order(world, id, cold, who, TaskType.PutDownObject, cold.Carrying);
                return;
            }
            // They keep trying, so they go on by themselves once a gate opens
            if (world.Tick - Math.Max(who.StoodAt, who.Since) > 2 * Stuck && _unreached.Add(cold.Carrying)) Clan.Post(world, $"Rescuer: {cold.Name} can't get to a bed with {world.Characters.Cold(load)?.Name}.");
            Order(world, id, cold, who, TaskType.PutSomeoneInBed, bed: bed);
            return;
        }
        if (who.Step == Step.Carry)
        {
            _skip[who.Patient] = world.Tick + 5 * Second;       // they're in bed, or got put down on the way
            Finish(world, slot, cold, who);
            return;
        }
        if (close)
        {
            if (who.Step != Step.BackOff && who.Step != Step.None) Go(world, who, Step.BackOff);
            Away(world, id, cold, at, who, enemies);
            return;
        }
        if (who.Step == Step.None) return;      // only standing back until it's quiet

        var body = hurt[found];
        if (enemies.Exists(e => Walker.Flat(e, body.At) < Safe))
        {
            if (who.Step != Step.Wait) Go(world, who, Step.Wait);
            Approach(world, id, cold, at, who, body.At, enemies);
            return;
        }
        // Someone worse off nearby goes first while nothing has been done yet
        bool kit = HasKit(cold, body.Cold);
        if (body.Aid && kit && CanAid(cold))
        {
            if (who.Step != Step.Aid) Go(world, who, Step.Aid);
            Order(world, id, cold, who, body.Cold.Race is { IsRobot: true } ? TaskType.FirstAidRobot : TaskType.FirstAidOrder, body.Id);
            return;
        }
        if (body.Down && CanLift(cold) && CarrySystem.CanBeLifted(body.Cold) && world.SystemOf<BedSystem>() is not null)
        {
            if (BedFor(world, slot, body.Slot, at) is null)
            {
                NoBed(world, body.Id, body.Cold);
                _skip[body.Id] = world.Tick + Rest;
                Finish(world, slot, cold, who);
                return;
            }
            if (who.Step != Step.Lift) Go(world, who, Step.Lift);
            Order(world, id, cold, who, TaskType.LiftPersonPlayerOrder, body.Id);
            return;
        }
        if (body.Aid && !kit) _skip[body.Id] = world.Tick + Rest;
        Finish(world, slot, cold, who);
    }

    void NoBed(World world, CharacterId patient, CharacterCold cold)
    {
        if (_noBed.Add(patient)) Clan.Post(world, $"Rescuer: there's no free bed for {cold.Name}.");
    }

    // Closer to the one who's down, but not too close to the enemies there
    void Approach(World world, CharacterId id, CharacterCold cold, Vector3 at, Rescuer who, Vector3 patient, List<Vector3> enemies)
    {
        float distance = Walker.Flat(at, patient), wanted = 2 * Safe;
        if (distance <= wanted + 100)
        {
            if (cold.OrderQueue.Front is not null) PlayerOrders.Stop(world, world.Characters.TryResolveNext(id, out int slot) ? slot : -1, cold);
            return;
        }
        var to = OnGround(world, patient + Vector3.Normalize((at - patient) with { Y = 0 }) * wanted);
        if (enemies.Exists(e => Walker.Flat(e, to) < 1.5f * Safe)) return;
        Order(world, id, cold, who, TaskType.MoveCusOrdered, point: to);
    }

    // Eight ways to run. The one that ends furthest from every enemy, if they can walk there
    void Away(World world, CharacterId id, CharacterCold cold, Vector3 at, Rescuer who, List<Vector3> enemies)
    {
        if (who.Given is { Row: TaskType.MoveCusOrdered } on && Mine(world, cold, who) && cold.OrderQueue.Front is not null
            && !enemies.Exists(e => Walker.Flat(e, on.Point) < 1.5f * Safe)) return;
        var ways = new List<(Vector3 To, float Room)>();
        for (int i = 0; i < 8; i++)
        {
            float turn = i * MathF.PI / 4;
            var to = OnGround(world, at + new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn)) * 2 * Safe);
            ways.Add((to, enemies.Min(e => Walker.Flat(e, to))));
        }
        foreach (var (to, _) in ways.OrderByDescending(w => w.Room))
        {
            if (!(world.Walkability.FindPath(at, to) is { Found: true } path && path.Points.Count > 0 && Walker.Flat(path.Points[^1], to) < 60)) continue;
            Order(world, id, cold, who, TaskType.MoveCusOrdered, point: to);
            return;
        }
    }

    static Vector3 OnGround(World world, Vector3 at) => at with { Y = world.Walkability.GroundHeight(at.X, at.Z, at.Y) };

    // No jobs and no fighting during a rescue. The switches go back to what they were when it's over
    static void Switch(World world, CharacterCold cold, Rescuer who)
    {
        if (who.Before is null) (who.Before, who.FromBell) = (cold.Orders & Switches, Walker.Alarm);
        cold.Orders |= Switches;
    }

    void Finish(World world, int slot, CharacterCold cold, Rescuer who)
    {
        if (cold.OrderQueue.Front is not null && Mine(world, cold, who)) PlayerOrders.Stop(world, slot, cold);
        who.Patient = CharacterId.None;
        Go(world, who, Step.None);
    }

    // My Alarm Bell mod switches the same things and puts them back when it stops. When the rescue began first, this waits until just after that.
    // When the bell rang first it gets its own switches back, and once it has stopped both are simply off
    void Release(World world, int slot, CharacterCold cold, Rescuer who)
    {
        if (cold.OrderQueue.Front is not null && who.Given is not null && Mine(world, cold, who) && !Walker.Alarm) PlayerOrders.Stop(world, slot, cold);
        (who.Step, who.Given, who.Fetch) = (Step.None, null, null);
        if (who.Before is not { } before || !who.FromBell && world.Tick - _belled < AfterBell) return;
        cold.Orders = cold.Orders & ~Switches | before;
        who.Before = null;
    }

    // ---- First aid kits

    static bool HasKit(CharacterCold cold, CharacterCold patient) => patient.Race is { IsRobot: true } ? Kit(cold, ItemInfo.RobotKitFunction) : Kit(cold, ItemInfo.FirstAidKitFunction);

    static bool Kit(CharacterCold cold, int function) => FirstAidSystem.OwnKit(cold, function) is not null;

    void FetchKit(World world, int slot, CharacterCold cold, Vector3 at, Rescuer who)
    {
        if (who.Fetch is null)
        {
            if (world.Tick < who.NextFetch || Kit(cold, ItemInfo.FirstAidKitFunction) || Walker.Alarm || !Walker.Free(cold) || Walker.Ordered(cold)) return;
            who.NextFetch = world.Tick + Rest;
            who.Chest = null;
            float best = 2500;
            foreach (var machine in world.Machines.All)
            {
                if (machine is not { Data.IsStorage: true, ShopStock: false, Storage: { } storage } || world.Buildings.Find(machine.Site) is not { Complete: true, Destroyed: false } site || site.Owner != Clan.Faction) continue;
                float far = Walker.Flat(site.Position, at);
                if (far < best && storage.Items.Exists(i => IsKit(i) && cold.Inventory!.HasRoomFor(i))) (best, who.Chest) = (far, site.Id);
            }
            if (who.Chest is null) return;
            who.Fetch = new Walker();
        }
        if (world.Buildings.Find(who.Chest!) is not { } chest || world.Machines.Find(who.Chest!)?.Storage is not { } there)
        {
            who.Fetch = null;
            return;
        }
        switch (who.Fetch.Reach(world, slot, cold, chest.Position, chest.Id))
        {
            case Walk.Going: return;
            case Walk.There when there.Items.Find(IsKit) is { } kit:
                int index = there.Items.IndexOf(kit);
                string section = kit.Section;
                there.Items.RemoveAt(index);
                if (!cold.Inventory!.Add(kit)) kit.Section = section;
                else
                {
                    _skip.Clear();      // now they can help whoever needed a kit
                    if (population?.Data is { } data) CharacterRefresh.Refresh(data, cold, CharacterRefreshKind.Equipment);
                    break;
                }
                there.Items.Insert(index, kit);
                break;
        }
        who.Fetch = null;
    }

    static bool IsKit(ItemInstance item) => item.ItemFunction == ItemInfo.FirstAidKitFunction && item.Charges > 0 && !item.IsLocked;

    // ---- Showing and saving

    void Publish() => Published = _rescuers.ToDictionary(r => r.Key, r => r.Value.Step switch
    {
        Step.Wait => "Waiting",
        Step.BackOff => "Backing off",
        Step.None when r.Value.Before is not null => "Standing back",
        Step.Aid => "First aid",
        Step.Lift => "Picking up",
        Step.Carry => "Carrying",
        _ => r.Value.Fetch is not null ? "Fetching a kit" : "On",
    });

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(1);
        w.Write(_rescuers.Count);
        foreach (var (id, who) in _rescuers)
        {
            w.Write(id);
            w.Write(who.Before is not null);
            w.Write((ushort)(who.Before ?? 0));
            w.Write(who.FromBell);
        }
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        _rescuers.Clear();
        if (r.ReadInt32() != 1) return;
        for (int i = r.ReadInt32(); i > 0; i--)
        {
            ulong id = r.ReadUInt64();
            bool switched = r.ReadBoolean();
            var before = (CharacterOrders)r.ReadUInt16() & Switches;
            _rescuers[id] = new Rescuer { Before = switched ? before : null, FromBell = r.ReadBoolean() };
        }
    }

    // For testing without the menu: MEITOU_RESCUER_TEST=2 makes the first two people rescuers and writes test.txt
    static readonly int TestTeam = int.TryParse(Environment.GetEnvironmentVariable("MEITOU_RESCUER_TEST"), out int n) ? n : 0;
    bool _tested;

    void Test(World world)
    {
        if (TestTeam == 0 || _tested) return;
        var people = Walker.People(world).Take(TestTeam).ToList();
        foreach (var p in people) Set(world, p.Id, true);
        _tested = _rescuers.Count > 0;      // on a server they come with their player
        if (_tested) Log(world, $"clan {Clan.Faction}: {string.Join(", ", people.Select(p => p.Cold.Name))}, {_rescuers.Count} rescuers");
    }

    void Log(World world, string text)
    {
        if (TestTeam > 0) File.AppendAllText(Path.Combine(folder, "test.txt"), $"{world.Tick}: {text}\n");
    }
}

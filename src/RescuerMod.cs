using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Network;
using Meitou.Simulation.Population;

namespace Rescuer;

// Rescuer: a job for one or more of your people. When someone goes down they go in, stop the bleeding and carry them to a bed, and keep out of the fight
public sealed class RescuerMod : IMod
{
    internal static readonly RescuerSettings Settings = new();

    public void Initialize(ModContext context)
    {
        context.AddSettings(Settings);
        context.RegisterCommand("rescuer.set", new RescuerCodec());
        context.RegisterSnapshotExtra("rescuer.view", new SharedCodec<(IReadOnlyDictionary<ulong, string> Rescuers, IReadOnlySet<CharacterId> OnTheirOwn)>());
        context.AddSystem("rescuer", build =>
        {
            var population = build.Find<PopulationSystem>();
            return new RescueClans(() => new RescueSystem(population, context.Folder));
        }, SystemAnchor.End);
        context.AddFrame(frame => RescueSystem.Receive(frame.Snapshot));
        context.AddUi(new RescuerUi());
    }
}

// Shown in the game under Settings, Mods
public sealed class RescuerSettings
{
    [Setting("Safe distance", Hint = "In metres. They wait until no enemy is this close to the one who's down, and back off when one comes this close to them", Min = 10, Max = 80, Step = 5)]
    public int Safe { get; set; } = 30;

    [Setting("How far they go", Hint = "In metres. People who go down further away than this are left alone", Min = 50, Max = 600, Step = 50)]
    public int Range { get; set; } = 300;

    [Setting("Treat people who can still walk", Hint = "Between rescues they also bandage people who are hurt but still on their feet")]
    public bool Walking { get; set; } = true;

    [Setting("Fetch first aid kits", Hint = "When they run out they take a new kit from your storage")]
    public bool Fetch { get; set; } = true;
}

public sealed record RescuerCommand(CharacterId Who, bool On) : SimCommand, IPausedCommand;

sealed class RescuerCodec : ICommandCodec<RescuerCommand>
{
    public void Write(BinaryWriter writer, RescuerCommand command)
    {
        writer.Write(command.Who.Slot);
        writer.Write(command.Who.Generation);
        writer.Write(command.On);
    }

    public RescuerCommand Read(BinaryReader reader, long tick) =>
        new(new CharacterId(reader.ReadInt32(), reader.ReadInt32()), reader.ReadBoolean()) { Tick = tick };
}

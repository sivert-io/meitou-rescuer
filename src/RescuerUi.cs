using Meitou.Game.Ui;
using Meitou.Simulation;

namespace Rescuer;

// The row on your people's right-click menu and the line on their panel. Runs on the interface thread, so it only reads what the system published
sealed class RescuerUi : IUiExtension
{
    public string Id => "rescuer";

    public void Register(UiRegistration registration)
    {
        registration.AddMenuVerbs(context =>
        {
            if (context.Target.Kind != UiMenuTargetKind.Character || context.Target.Character is not { IsPlayer: true, Imprisoned: false, Animal: false } person) return [];
            if (person.Body is { Dead: true } || Coop.Theirs(person) || Walker.OnTheirOwn.Contains(person.Id)) return [];
            bool on = RescueSystem.Published.ContainsKey(person.LastingId.Value);
            return [new UiMenuVerb(on ? "Stop being rescuer" : "Make rescuer", () => context.Enqueue(new RescuerCommand(person.Id, !on) { Tick = context.Tick }))];
        });
        registration.AddCharacterPanelLines(context =>
        {
            if (context.Character is not { IsPlayer: true, Imprisoned: false, Animal: false } person || Coop.Theirs(person) || Walker.OnTheirOwn.Contains(person.Id)) return [];
            // Someone from before the mod may have no lasting id yet. The command gives them one
            bool on = RescueSystem.Published.TryGetValue(person.LastingId.Value, out string? doing);
            return [new UiCharacterLine("Rescuer", on ? doing! : "Off", null,
                on ? "Brings people who go down to a bed, and stays away from the fight." : "Make them a rescuer in the right-click menu, or click here.",
                () => context.Enqueue(new RescuerCommand(person.Id, !on) { Tick = context.Tick }))];
        });
    }
}

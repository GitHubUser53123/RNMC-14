using Content.Server._RMC14.Rules;
using Content.Server._RMC14.Rules.DistressSignal;
using Content.Server._RMC14.Announce;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Radio.EntitySystems;
using Content.Shared._RMC14.AlertLevel;
using Content.Shared._RMC14.Announce;
using Content.Shared._RMC14.ARES;
using Content.Shared._RMC14.ARES.Logs;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Marines.GroundsideOperations;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Survivor; // rnmc14
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Radio;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Marines;

public sealed partial class MarineAnnounceSystem : SharedMarineAnnounceSystem
{
    [Dependency] private IAdminLogManager _adminLogs = default!;
    [Dependency] private RMCAlertLevelSystem _alertLevel = default!;
    [Dependency] private RMCAnnouncementOverlaySystem _announcementOverlay = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private ARESCoreSystem _core = default!;
    [Dependency] private CMDistressSignalRuleSystem _distressSignal = default!;
    [Dependency] private SharedDropshipSystem _dropship = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SquadSystem _squad = default!;

    private static readonly EntProtoId<ARESLogTypeComponent> LogCat = "ARESTabAnnouncementLogs";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MarineCommunicationsComputerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MarineCommunicationsComputerComponent, BoundUIOpenedEvent>(OnBUIOpened);

        SubscribeLocalEvent<RMCAlertLevelChangedEvent>(OnAlertLevelChanged);
        SubscribeLocalEvent<RMCPlanetComponent, RMCPlanetAddedEvent>(OnPlanetAdded);

        Subs.BuiEvents<MarineCommunicationsComputerComponent>(MarineCommunicationsComputerUI.Key,
            subs =>
            {
                subs.Event<MarineCommunicationsDesignatePrimaryLZMsg>(OnMarineCommunicationsDesignatePrimaryLZMsg);
            });
        Subs.BuiEvents<GroundsideOperationsConsoleComponent>(GroundsideOperationsConsoleUi.Key,
            subs =>
            {
                subs.Event<MarineCommunicationsDesignatePrimaryLZMsg>(OnGroundsideOperationsDesignatePrimaryLZMsg);
            });
    }

    private void OnMapInit(Entity<MarineCommunicationsComputerComponent> computer, ref MapInitEvent args)
    {
        UpdatePlanetMap(computer);
    }

    private void OnBUIOpened(Entity<MarineCommunicationsComputerComponent> computer, ref BoundUIOpenedEvent args)
    {
        UpdatePlanetMap(computer);
    }

    private void OnPlanetAdded(Entity<RMCPlanetComponent> ent, ref RMCPlanetAddedEvent args)
    {
        UpdateCommunicationsComputers();
    }

    private void OnAlertLevelChanged(ref RMCAlertLevelChangedEvent ev)
    {
        UpdateCommunicationsComputers();
    }

    private void UpdateCommunicationsComputers()
    {
        var computers = EntityQueryEnumerator<MarineCommunicationsComputerComponent>();
        while (computers.MoveNext(out var uid, out var computer))
        {
            UpdatePlanetMap((uid, computer));
        }
    }

    private void OnMarineCommunicationsDesignatePrimaryLZMsg(
        Entity<MarineCommunicationsComputerComponent> computer,
        ref MarineCommunicationsDesignatePrimaryLZMsg args)
    {
        var user = args.Actor;
        if (!computer.Comp.CanDesignateLZ)
            return;

        if (!TryGetEntity(args.LZ, out var lz))
        {
            Log.Warning($"{ToPrettyString(user)} tried to designate invalid entity {args.LZ} as primary LZ!");
            return;
        }

        if (!_dropship.TryDesignatePrimaryLZ(user, lz.Value))
            return;

        _core.CreateARESLog(computer, LogCat, (string)$"{Name(args.Actor)} designated Primary LZ as: {Name(lz.Value)}");
    }

    private void OnGroundsideOperationsDesignatePrimaryLZMsg(
        Entity<GroundsideOperationsConsoleComponent> ent,
        ref MarineCommunicationsDesignatePrimaryLZMsg args)
    {
        if (TryComp(ent, out MarineCommunicationsComputerComponent? communications))
            OnMarineCommunicationsDesignatePrimaryLZMsg((ent.Owner, communications), ref args);
    }

    private void UpdatePlanetMap(Entity<MarineCommunicationsComputerComponent> computer)
    {
        computer.Comp.Planet = _distressSignal.SelectedPlanetMapName ?? string.Empty;
        computer.Comp.Operation = _distressSignal.OperationName ?? string.Empty;
        computer.Comp.LandingZones.Clear();

        if (computer.Comp.CanDesignateLZ)
        {
            foreach (var (id, metaData) in _dropship.GetPrimaryLZCandidates())
            {
                computer.Comp.LandingZones.Add(new LandingZone(GetNetEntity(id), metaData.EntityName));
            }
        }

        computer.Comp.LandingZones.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
        computer.Comp.DistressBeaconEnabled = computer.Comp.CanTransmitDistress && _alertLevel.IsRedOrDeltaAlert();
        Dirty(computer);
    }

    public override void AnnounceToMarines(
        string message,
        SoundSpecifier? sound = null,
        Filter? filter = null,
        RMCAnnouncementOverlay? overlay = null)
    {
        filter ??= GetAnnouncementFilter();

        _chatManager.ChatMessageToManyFiltered(filter, ChatChannel.Radio, message, message, default, false, true, null);
        _audio.PlayGlobal(sound ?? DefaultAnnouncementSound, filter, true, AudioParams.Default.WithVolume(-2f));
        _announcementOverlay.Show(overlay, filter);
    }

    public override void AnnounceHighCommand(
        string message,
        string? author = null,
        SoundSpecifier? sound = null)
    {
        var wrappedMessage = FormatHighCommand(author, message);
        AnnounceToMarines(wrappedMessage, sound);
    }

    public override void AnnounceRadio(
        EntityUid sender,
        string message,
        ProtoId<RadioChannelPrototype> channel)
    {
        base.AnnounceRadio(sender, message, channel);

        _adminLogs.Add(LogType.RMCMarineAnnounce, $"{ToPrettyString(sender):source} marine announced radio message: {message}");
        _radio.SendRadioMessage(sender, message, channel, sender);
    }

    public override void AnnounceARESStaging(
        EntityUid? source,
        string message,
        SoundSpecifier? sound = null,
        LocId? announcement = null,
        RMCAnnouncementOverlay? overlay = null)
    {
        base.AnnounceARESStaging(source, message, sound, announcement, overlay);

        message = FormatARESStaging(announcement, message);

        AnnounceToMarines(message, sound, overlay: overlay);
        _adminLogs.Add(LogType.RMCMarineAnnounce, $"{ToPrettyString(source):player} ARES announced message: {message}");
    }

    public override void AnnounceSquad(string message, EntProtoId<SquadTeamComponent> squad, SoundSpecifier? sound = null)
    {
        base.AnnounceSquad(message, squad, sound);

        var filter = Filter.Empty().AddWhereAttachedEntity(e => _squad.IsInSquad(e, squad));

        _chatManager.ChatMessageToManyFiltered(filter, ChatChannel.Radio, message, message, default, false, true, null);
        _audio.PlayGlobal(sound ?? DefaultSquadSound, filter, true, AudioParams.Default.WithVolume(-2f));
    }

    public override void AnnounceSquad(
        string message,
        EntityUid squad,
        SoundSpecifier? sound = null,
        RMCAnnouncementOverlay? overlay = null)
    {
        base.AnnounceSquad(message, squad, sound, overlay);

        var filter = Filter.Empty().AddWhereAttachedEntity(e => _squad.IsInSquad(e, squad));

        _chatManager.ChatMessageToManyFiltered(filter, ChatChannel.Radio, message, message, default, false, true, null);
        _audio.PlayGlobal(sound ?? DefaultSquadSound, filter, true, AudioParams.Default.WithVolume(-2f));
        _announcementOverlay.Show(overlay, filter);
    }

    public override void AnnounceSingle(string message, EntityUid receiver, SoundSpecifier? sound = null)
    {
        base.AnnounceSingle(message, receiver, sound);

        if (TryComp(receiver, out ActorComponent? actor))
            _chatManager.ChatMessageToOne(ChatChannel.Radio, message, message, default, false, actor.PlayerSession.Channel);

        _audio.PlayEntity(sound, receiver, receiver, AudioParams.Default.WithVolume(-2f));
    }

    protected override void AnnounceSignedUi(
        EntityUid sender,
        string message,
        string author,
        string name,
        SoundSpecifier? sound,
        Filter? filter,
        bool excludeSurvivors)
    {
        var uiMessage = message;
        var request = new AnnouncementRequest
        {
            Message = uiMessage,
            Preset = "MarineCommand",
            Target = AnnouncementTarget.Marines,
            Speaker = sender,
            ShowSprite = true
        };

        var uiFilter = filter == null
            ? Filter.Empty().AddWhereAttachedEntity(e => HasComp<MarineComponent>(e) || HasComp<GhostComponent>(e))
            : Filter.Empty().AddPlayers(filter.Recipients);

        if (excludeSurvivors)
            uiFilter.RemoveWhereAttachedEntity(HasComp<RMCSurvivorComponent>);

        _generalAnnounce.AnnounceAdvanced(request, uiFilter);
    }

    public override void AnnounceOverwatchSquad(
        EntityUid sender,
        string message,
        EntityUid squad,
        Color squadColor,
        string squadName,
        SoundSpecifier? sound = null)
    {
        var colorHex = squadColor.ToHex();
        var chatMessage =
            $"[color={colorHex}][bold]Overwatch:[/bold] transmits: [font size=16][bold]{message}[/bold][/font][/color]";

        AnnounceSquad(chatMessage, squad, sound);

        var title = BuildOverwatchTitle(squadName);
        var styleOverride = new AnnouncementStyleOverride
        {
            PrimaryColor = squadColor,
            TitleColor = squadColor
        };

        var request = new AnnouncementRequest
        {
            Message = $"Overwatch transmits: {message}",
            Preset = "MarineOverwatch",
            Target = AnnouncementTarget.Marines,
            Title = title,
            ShowSprite = true,
            StyleOverride = styleOverride
        };

        var filter = Filter.Empty().AddWhereAttachedEntity(e => _squad.IsInSquad(e, squad));
        _generalAnnounce.AnnounceAdvanced(request, filter);
    }

    public override void AnnounceAlertLevel(RMCAlertLevels level, string message, Filter? filter = null)
    {
        var (title, color, decalState) = BuildAlertLevelStyle(level);
        var styleOverride = new AnnouncementStyleOverride
        {
            PrimaryColor = color,
            TitleColor = color
        };

        var request = new AnnouncementRequest
        {
            Message = message,
            Preset = "MarineAlertLevel",
            Target = AnnouncementTarget.Marines,
            Title = title,
            ShowSprite = false,
            StyleOverride = styleOverride
        };

        if (!string.IsNullOrEmpty(decalState))
        {
            request.DecalRsi = "/Textures/_RMC14/Structures/Machines/status_display.rsi";
            request.DecalState = decalState;
            request.DecalPlacement = AnnouncementDecalPlacement.ReplaceSprite;
            request.DecalScale = 3.0f;
        }

        if (filter != null)
            _generalAnnounce.AnnounceAdvanced(request, filter);
        else
            _generalAnnounce.AnnounceAdvanced(request);
    }

    private static (string Title, Color Color, string? DecalState) BuildAlertLevelStyle(RMCAlertLevels level)
    {
        var title = $"ALERT LEVEL: {level.ToString().ToUpperInvariant()}";
        var color = level switch
        {
            RMCAlertLevels.Green => Color.LawnGreen,
            RMCAlertLevels.Blue => Color.DodgerBlue,
            RMCAlertLevels.Red => Color.Red,
            RMCAlertLevels.Delta => Color.DarkRed,
            _ => Color.White
        };

        var decalState = level switch
        {
            RMCAlertLevels.Green => null,
            RMCAlertLevels.Blue => "bluealert",
            RMCAlertLevels.Red => "redalert",
            RMCAlertLevels.Delta => "evac",
            _ => "default"
        };

        return (title, color, decalState);
    }

    private static string BuildOverwatchTitle(string squadName)
    {
        var trimmed = squadName.Trim();
        const string suffix = " Squad";
        if (trimmed.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^suffix.Length].Trim();

        if (string.IsNullOrWhiteSpace(trimmed))
            trimmed = squadName.Trim();

        return $"{trimmed.ToUpperInvariant()} OVERWATCH";
    }
}

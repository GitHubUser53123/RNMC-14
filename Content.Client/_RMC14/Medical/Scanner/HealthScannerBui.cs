using System.Globalization;
using Content.Client._RMC14.Medical.HUD;
using Content.Client.Message;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.HUD;
using Content.Shared._RMC14.Medical.HUD.Components;
using Content.Shared._RMC14.Medical.HUD.Systems;
using Content.Shared._RMC14.Medical.Scanner;
using Content.Shared._RMC14.Medical.Unrevivable;
using Content.Shared._RMC14.Medical.Wounds;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Temperature;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._RMC14.Medical.Scanner;

[UsedImplicitly]
public sealed class HealthScannerBui : BoundUserInterface
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;

    [ViewVariables]
    private HealthScannerWindow? _window;
    private NetEntity _lastTarget;

    private readonly ShowHolocardIconsSystem _holocardIcons;
    private readonly SkillsSystem _skills;

    private Dictionary<EntProtoId<SkillDefinitionComponent>, int> BloodPackSkill = new() { ["RMCSkillSurgery"] = 1 };
    private Dictionary<EntProtoId<SkillDefinitionComponent>, int> DefibSkill = new() { ["RMCSkillMedical"] = 2 };
    private Dictionary<EntProtoId<SkillDefinitionComponent>, int> LarvaSurgerySkill = new() { ["RMCSkillSurgery"] = 2 };

    private const int MaxAdviceRecommendations = 4;

    public HealthScannerBui(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _holocardIcons = _entities.System<ShowHolocardIconsSystem>();
        _skills = _entities.System<SkillsSystem>();
    }

    protected override void Open()
    {
        base.Open();

        var window = EnsureWindow();
        window.ShowServerLoadingPulse();
        if (!window.IsOpen)
            window.OpenCentered();

        if (State is HealthScannerBuiState state)
            UpdateState(state);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is HealthScannerBuiState uiState)
            UpdateState(uiState);
    }

    private void UpdateState(HealthScannerBuiState uiState)
    {
        _window = EnsureWindow();
        _window.ShowServerLoadingPulse();

        if (_entities.GetEntity(uiState.Target) is not { Valid: true } target)
            return;

        _lastTarget = uiState.Target;

        _window.PatientLabel.Text = Loc.GetString("rmc-health-analyzer-patient", ("name", Identity.Name(target, _entities, _player.LocalEntity)));

        var damage = uiState.Damage;
        AddGroup(_window.BruteLabel, Color.FromHex("#DF3E3E"), damage.Brute, damage.UntreatedBruteWounds, Loc.GetString("rmc-health-analyzer-brute"));
        AddGroup(_window.BurnLabel, Color.FromHex("#FFB833"), damage.Burn, damage.UntreatedBurnWounds, Loc.GetString("rmc-health-analyzer-burn"));
        AddGroup(_window.ToxinLabel, Color.FromHex("#25CA4C"), damage.Toxin, false, Loc.GetString("rmc-health-analyzer-toxin"));
        AddGroup(_window.OxygenLabel, Color.FromHex("#2E93DE"), damage.Airloss, false, Loc.GetString("rmc-health-analyzer-oxygen"));
        if (damage.Genetic > 0)
        {
            _window.CloneBox.Visible = true;
            AddGroup(_window.CloneLabel, Color.FromHex("#02c9c0"), damage.Genetic, false, Loc.GetString("rmc-health-analyzer-clone"));
        }
        else
            _window.CloneBox.Visible = false;

        var isPermaDead = uiState.PermaDead;

        _window.HealthBar.MinValue = 0;
        _window.HealthBar.MaxValue = 100;
        if (uiState.HasIncapThreshold)
        {
            var threshold = uiState.IncapThreshold;
            var remaining = threshold - damage.Total;

            if (isPermaDead)
            {
                _window.HealthBar.Value = 100;
                _window.HealthBar.ModulateSelfOverride = Color.Red;
                _window.HealthBarText.Text = Loc.GetString("rmc-health-analyzer-permadead");
            }
            else
            {
                _window.HealthBar.ModulateSelfOverride = null;
                //Scale negative values with how close to death we are - if we have a different crit and dead state
                if (remaining < 0 && uiState.HasDeadThreshold && uiState.DeadThreshold != threshold)
                    threshold = uiState.DeadThreshold - threshold;

                var healthValue = threshold.Float() == 0 ? 0 : remaining.Float() / threshold.Float() * 100f;
                _window.HealthBar.Value = healthValue;

                var healthString = MathHelper.CloseTo(healthValue, 100) ? "100%" : $"{healthValue:F2}%";

                _window.HealthBarText.Text = Loc.GetString("rmc-health-analyzer-healthy", ("percent", healthString));
            }
        }
        else if (isPermaDead)
        {
            _window.HealthBar.Value = 100;
            _window.HealthBar.ModulateSelfOverride = Color.Red;
            _window.HealthBarText.Text = Loc.GetString("rmc-health-analyzer-permadead");
        }
        else
        {
            _window.HealthBar.Value = 100;
            _window.HealthBar.ModulateSelfOverride = null;
            _window.HealthBarText.Text = Loc.GetString("rmc-health-analyzer-healthy", ("percent", "100%"));
        }

        _window.ChangeHolocardButton.Text = Loc.GetString("ui-health-scanner-holocard-change");
        if (_player.LocalEntity is { } viewer &&
            _skills.HasSkill(viewer, HolocardSystem.SkillType, HolocardSystem.MinimumRequiredSkill))
        {
            _window.ChangeHolocardButton.Disabled = false;
            _window.ChangeHolocardButton.ToolTip = "";
        }
        else
        {
            _window.ChangeHolocardButton.Disabled = true;
            _window.ChangeHolocardButton.ToolTip = Loc.GetString("ui-holocard-change-insufficient-skill");
        }

        if (_entities.TryGetComponent(target, out HolocardStateComponent? holocardComponent) &&
            _holocardIcons.TryGetDescription((target, holocardComponent), out var description) &&
            _holocardIcons.TryGetHolocardColor((target, holocardComponent), out var color))
        {
            _window.HolocardDescription.Text = description;
            if (_window.HolocardPanel.PanelOverride is StyleBoxFlat panel)
                panel.BackgroundColor = color.Value;
        }
        else
        {
            _window.HolocardDescription.Text = Loc.GetString("hc-none-description");
            _window.HolocardPanel.ModulateSelfOverride = null;
            if (_window.HolocardPanel.PanelOverride is StyleBoxFlat panel)
                panel.BackgroundColor = Color.Transparent;
        }

        _window.ChemicalsContainer.DisposeAllChildren();

        var anyChemicals = false;
        var anyUnknown = false;
        if (uiState.Chemicals != null)
        {
            foreach (var reagent in uiState.Chemicals.Contents)
            {
                if (!_prototype.TryIndexReagent(reagent.Reagent.Prototype, out ReagentPrototype? prototype))
                    continue;

                if (prototype.Unknown)
                {
                    // TODO RMC14 these shouldn't be setting sent to the client
                    anyUnknown = true;
                    continue;
                }

                var text = $"{reagent.Quantity.Float():F1} {prototype.LocalizedName}";
                if (prototype.Overdose != null && reagent.Quantity > prototype.Overdose)
                    text = $"[bold][color=red]{FormattedMessage.EscapeText(text)} OD[/color][/bold]";

                var label = new RichTextLabel();
                label.SetMarkupPermissive(text);
                _window.ChemicalsContainer.AddChild(label);
                anyChemicals = true;
            }
        }

        _window.UnknownReagentsLabel.SetMarkupPermissive(Loc.GetString("rmc-health-analyzer-unknown-reagents"));
        _window.UnknownChemicalsPanel.Visible = anyUnknown;
        _window.ChemicalContentsLabel.Visible = anyChemicals;
        _window.ChemicalContentsSeparator.Visible = anyChemicals;
        _window.ChemicalsContainer.Visible = anyChemicals;

        _window.BloodTypeLabel.Text = "Blood:";
        var bloodMsg = new FormattedMessage();
        bloodMsg.PushColor(Color.FromHex("#25B732"));

        var percentage = uiState.MaxBlood == 0 ? 100 : uiState.Blood.Float() / uiState.MaxBlood.Float() * 100f;
        var percentageString = MathHelper.CloseTo(percentage, 100) ? "100%" : $"{percentage:F1}%";
        bloodMsg.AddText($"{percentageString}, {uiState.Blood}cl");
        bloodMsg.Pop();
        _window.BloodAmountLabel.SetMessage(bloodMsg);

        if (uiState.Bleeding)
            _window.Bleeding.SetMarkup(" [bold][color=#DF3E3E]\\[Bleeding\\][/color][/bold]");
        else
            _window.Bleeding.SetMessage(string.Empty);

        var temperatureMsg = new FormattedMessage();
        if (uiState.Temperature is { } temperatureKelvin)
        {
            var celsius = TemperatureHelpers.KelvinToCelsius(temperatureKelvin);
            var fahrenheit = TemperatureHelpers.KelvinToFahrenheit(temperatureKelvin);
            temperatureMsg.AddText($"{celsius:F1}ºC ({fahrenheit:F1}ºF)");
        }
        else
        {
            temperatureMsg.AddText("None");
        }

        _window.BodyTemperatureLabel.SetMessage(temperatureMsg);

        _window.AdviceContainer.DisposeAllChildren();
        //Medication Advice
        if (!isPermaDead)
        {
            _window.MedicalAdviceLabel.Visible = true;
            _window.MedicalAdviceSeparator.Visible = true;
            MedicalAdvice(uiState, _window);
            if (_window.AdviceContainer.ChildCount == 0)
            {
                _window.MedicalAdviceLabel.Visible = false;
                _window.MedicalAdviceSeparator.Visible = false;
            }
        }
        else
        {
            _window.MedicalAdviceLabel.Visible = false;
            _window.MedicalAdviceSeparator.Visible = false;
        }


        if (!_window.IsOpen)
        {
            _window.OpenCentered();
        }
    }

    private void OpenChangeHolocardUI(BaseButton.ButtonEventArgs obj)
    {
        if (_player.LocalEntity is { } viewer)
            SendMessage(new OpenChangeHolocardUIEvent(_entities.GetNetEntity(viewer), _lastTarget));
    }

    private static void AddGroup(RichTextLabel label, Color color, Content.Shared.FixedPoint.FixedPoint2 damage, bool untreated, string labelStr)
    {
        var msg = new FormattedMessage();
        msg.AddText($"{labelStr}: ");
        msg.PushColor(color);

        var text = damage
            .Int()
            .ToString(CultureInfo.InvariantCulture);
        if (untreated)
            msg.AddText($"{{{text}}}");
        else
            msg.AddText(text);

        msg.Pop();
        label.SetMessage(msg);
    }

    private void MedicalAdvice(HealthScannerBuiState uiState, HealthScannerWindow window)
    {
        if (_player.LocalEntity is not { } viewer)
            return;

        var recommendations = new List<AdviceRecommendation>();

        //Defibrilation related
        if (uiState.MobState == MobState.Dead)
        {
            if (uiState.Advice.NeedsEpinephrine)
            {
                AddAdviceCandidate(recommendations, 100, Loc.GetString("rmc-health-analyzer-advice-epinedrine"));
            }
            else
            {
                var defib = string.Empty;
                var priority = 0;
                if (uiState.Advice.ShowRepeatedDefibWarning)
                {
                    defib = Loc.GetString("rmc-health-analyzer-advice-defib-repeated");
                    priority = 96;
                }
                else if (uiState.Advice.ShowDefib)
                {
                    defib = Loc.GetString("rmc-health-analyzer-advice-defib");
                    priority = 95;
                }

                if (defib != string.Empty && !_skills.HasAllSkills(viewer, DefibSkill))
                    defib = $"[color=#858585]{defib}[/color]";

                if (defib != string.Empty)
                    AddAdviceCandidate(recommendations, priority, defib);
            }

            if (uiState.Advice.ShowCpr)
                AddAdviceCandidate(recommendations, 92, Loc.GetString("rmc-health-analyzer-advice-cpr"));
        }

        //Surgery related
        if (_entities.TryGetComponent(target, out HolocardStateComponent? holocardComponent) &&
            holocardComponent.HolocardStatus == HolocardStatus.Xeno)
        {
            string larvaSurgery = Loc.GetString("rmc-health-analyzer-advice-larva-surgery");
            if (!_skills.HasAllSkills(viewer, LarvaSurgerySkill))
                larvaSurgery = $"[color=#858585]{larvaSurgery}[/color]";
            AddAdvice(Loc.GetString("rmc-health-analyzer-advice-larva-surgery"), window);
        }

        //TODO RMC14 more surgery advice

        //Wound related
        if (uiState.Advice.ShowBruteWounds)
            AddAdviceCandidate(recommendations, 72, Loc.GetString("rmc-health-analyzer-advice-brute-wounds"));

        if (uiState.Advice.ShowBurnWounds)
            AddAdviceCandidate(recommendations, 71, Loc.GetString("rmc-health-analyzer-advice-burn-wounds"));

        //Blood related
        if (uiState.Advice.ShowBloodPack)
        {
            string bloodpack = Loc.GetString("rmc-health-analyzer-advice-blood-pack");
            if (!_skills.HasAllSkills(viewer, BloodPackSkill))
                bloodpack = $"[color=#858585]{bloodpack}[/color]";
            AddAdviceCandidate(recommendations, 78, bloodpack);
        }

        if (uiState.Advice.ShowFood)
            AddAdviceCandidate(recommendations, 25, Loc.GetString("rmc-health-analyzer-advice-food"));

        //Damage related
        if (uiState.Advice.ShowCprCrit)
            AddAdviceCandidate(recommendations, 84, Loc.GetString("rmc-health-analyzer-advice-cpr-crit"));

        if (uiState.Advice.ShowDexalin)
            AddAdviceCandidate(recommendations, 82, Loc.GetString("rmc-health-analyzer-advice-dexalin"));

        if (uiState.Advice.ShowBicaridine)
            AddAdviceCandidate(recommendations, 58, Loc.GetString("rmc-health-analyzer-advice-bicaridine"));

        if (uiState.Advice.ShowKelotane)
            AddAdviceCandidate(recommendations, 57, Loc.GetString("rmc-health-analyzer-advice-kelotane"));

        if (uiState.Advice.ShowDylovene)
            AddAdviceCandidate(recommendations, 60, Loc.GetString("rmc-health-analyzer-advice-dylovene"));

        //TODO RMC14 Clone damage advice

        recommendations.Sort((a, b) =>
        {
            var priority = b.Priority.CompareTo(a.Priority);
            return priority != 0 ? priority : a.Sequence.CompareTo(b.Sequence);
        });

        var count = Math.Min(MaxAdviceRecommendations, recommendations.Count);
        for (var i = 0; i < count; i++)
            AddAdvice(recommendations[i], window);
    }

    private static void AddAdviceCandidate(List<AdviceRecommendation> recommendations, int priority, string text)
    {
        recommendations.Add(new AdviceRecommendation(priority, recommendations.Count, text));
    }

    private static void AddAdvice(AdviceRecommendation recommendation, HealthScannerWindow window)
    {
        var accent = AdviceAccentColor(recommendation.Priority);
        var panel = new PanelContainer
        {
            HorizontalExpand = true,
            Margin = new Thickness(0, 0, 0, 5),
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#10191E"),
                BorderColor = Color.FromHex("#263A42"),
                BorderThickness = new Thickness(1),
            },
        };

        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            Margin = new Thickness(7, 5),
            HorizontalExpand = true,
        };
        panel.AddChild(row);

        row.AddChild(new PanelContainer
        {
            MinSize = new Vector2(5, 24),
            Margin = new Thickness(0, 0, 7, 0),
            PanelOverride = new StyleBoxFlat { BackgroundColor = accent },
        });

        var label = new RichTextLabel();
        label.SetMarkupPermissive(recommendation.Text);
        label.HorizontalExpand = true;
        row.AddChild(label);

        window.AdviceContainer.AddChild(panel);
    }

    private static Color AdviceAccentColor(int priority)
    {
        if (priority >= 90)
            return Color.FromHex("#B64646");
        if (priority >= 70)
            return Color.FromHex("#D2A95D");
        return Color.FromHex("#5B88B0");
    }

    private readonly record struct AdviceRecommendation(int Priority, int Sequence, string Text);
}

using Microsoft.FeatureManagement;
using Tevling.Shared;
using Tevling.Strava;
using Tevling.Utils;
using Athlete = Tevling.Model.Athlete;

namespace Tevling.Components;

public partial class ChallengeForm : ComponentBase
{
    [Inject] private IAuthenticationService AuthenticationService { get; set; } = null!;
    [Inject] private IAthleteService AthleteService { get; set; } = null!;
    [Inject] private IChallengeService ChallengeService { get; set; } = null!;
    [Inject] private IBrowserTime BrowserTime { get; set; } = null!;
    [Inject] private IFeatureManager FeatureManager { get; set; } = null!;

    [Parameter] public string SubmitLabel { get; set; } = "Submit";
    [Parameter] public string CancelLabel { get; set; } = "Cancel";
    [Parameter] public Action<ChallengeFormModel>? OnSubmit { get; set; }
    [Parameter] public Func<ChallengeFormModel, Task>? OnSubmitAsync { get; set; }
    [Parameter] public Action? OnCancel { get; set; }
    [Parameter] public Func<Task>? OnCancelAsync { get; set; }
    [Parameter] public Challenge? EditChallenge { get; set; }

    [SupplyParameterFromForm] public ChallengeFormModel Challenge { get; set; } = new();

    private List<ChallengeTemplate> Templates { get; set; } = [];
    private List<ChallengeGroup> ChallengeGroups { get; set; } = [];
    private string ChallengeGroupName { get; set; } = string.Empty;
    private Dictionary<int, bool> TemplatesSelectedForDeletion { get; set; } = [];
    private Dictionary<int, bool> ChallengeGroupsSelectedForDeletion { get; set; } = [];
    
    private const int MaximumSuggestions = 10;
    private Challenge? _loadedChallenge;
    private bool _dailyGoalEnabled;
    private DropdownSearch<ActivityType>? _dropdownSearchRefActivityTypes;
    private DropdownSearch<Athlete>? _dropdownSearchRefAthletes;
    private Athlete Athlete { get; set; } = default!;
    private string BrowserTimeZoneId { get; set; } = ChallengePeriod.DefaultTimeZoneId;
    private DateOnly Today => ChallengePeriod.GetDate(DateTimeOffset.UtcNow, BrowserTimeZoneId);
    private IEnumerable<ActivityType> ActivityTypes =>
        Enum.GetValues<ActivityType>().Where(t => !NeedsDistance || t.HasDistance());
    private static ChallengeMeasurement[] GoalMeasurementOptions =>
    [
        ChallengeMeasurement.Time,
        ChallengeMeasurement.Distance,
        ChallengeMeasurement.Elevation,
        ChallengeMeasurement.Calories,
    ];
    private bool IsDailyGoal => Challenge.Measurement == ChallengeMeasurement.DailyGoal;
    private bool NeedsDistance => IsDailyGoal && Challenge.GoalMeasurements.Count > 0 &&
        Challenge.GoalMeasurements.All(
            m => m is ChallengeMeasurement.Distance or ChallengeMeasurement.Elevation);
    private bool HasParticipants =>
        EditChallenge is not null && (EditChallenge.Athletes?.Count > 0 || EditChallenge.Goals?.Count > 0);
    // The goals of the participants depend on the type, dates and what they can choose from
    private bool IsLocked => HasParticipants && EditChallenge!.Measurement == ChallengeMeasurement.DailyGoal;
    private bool CanUseDailyGoal => !HasParticipants || IsLocked;
    private static Func<Athlete, string> AthletesDisplayFunc => athlete => athlete.Name;
    private string GoalUnitLabel => Challenge.Measurement switch
    {
        ChallengeMeasurement.Distance => Loc["GoalUnitDistance"],
        ChallengeMeasurement.Time => Loc["GoalUnitTime"],
        ChallengeMeasurement.Elevation => Loc["GoalUnitElevation"],
        ChallengeMeasurement.Calories => Loc["GoalUnitCalories"],
        _ => string.Empty,
    };

    private string GoalStep => Challenge.Measurement switch
    {
        ChallengeMeasurement.Distance => "10",
        ChallengeMeasurement.Time => "1",
        ChallengeMeasurement.Elevation => "100",
        ChallengeMeasurement.Calories => "100",
        _ => "1",
    };
    protected override async Task OnInitializedAsync()
    {
        Athlete = await AuthenticationService.GetCurrentAthleteAsync();
        BrowserTimeZoneId = ChallengePeriod.NormalizeTimeZoneId(await BrowserTime.GetTimeZoneId());
        _dailyGoalEnabled = await FeatureManager.IsEnabledAsync(FeatureFlag.DailyGoalChallenges);
        ChallengeTemplate[] templates = await ChallengeService.GetChallengeTemplatesAsync(Athlete.Id);
        Templates = [.. templates];
        foreach (ChallengeTemplate challengeTemplate in templates)
        {
            TemplatesSelectedForDeletion[challengeTemplate.Id] = false;
        }
        
        ChallengeGroups = [.. await ChallengeService.GetChallengeGroupsAsync(Athlete.Id)];
        foreach (ChallengeGroup group in ChallengeGroups)
        {
            ChallengeGroupsSelectedForDeletion[group.Id] = false;
        }
    }

    private void DeleteTemplates()
    {
        int[] keysToDelete = [.. TemplatesSelectedForDeletion.Where(t => t.Value).Select(t => t.Key)];
        foreach (int key in keysToDelete)
        {
            _ = DeleteTemplate(key);
            TemplatesSelectedForDeletion.Remove(key);
        }
    }

    private async Task DeleteTemplate(int templateId)
    {
        await ChallengeService.DeleteChallengeTemplateAsync(templateId);
        Templates = [.. await ChallengeService.GetChallengeTemplatesAsync(Athlete.Id)];
    }

    private void LoadSelectedTemplate(object? value)
    {
        if (value is not null && int.TryParse(value.ToString(), out int index) && index < Templates.Count && CanLoad(Templates[index]))
        {
            LoadTemplate(Templates[index]);
        }
    }

    private bool CanLoad(ChallengeTemplate template)
    {
        return template.Measurement != ChallengeMeasurement.DailyGoal || (_dailyGoalEnabled && CanUseDailyGoal);
    }

    private void LoadTemplate(ChallengeTemplate template)
    {
        Challenge = new ChallengeFormModel
        {
            Start = Today,
            End = Today.AddMonths(1),
            TimeZoneId = EditChallenge?.TimeZoneId ?? BrowserTimeZoneId,
            CreatedBy = Athlete.Id,
            Title = template.Title,
            Description = template.Description,
            Measurement = template.Measurement,
            IndividualGoal = template.IndividualGoal,
            GoalMeasurements = [.. template.GoalMeasurements],
            ActivityTypes = template.ActivityTypes,
            IsPrivate = template.IsPrivate,
            InvitedAthletes = [],
        };
    }

    private async Task CreateChallengeTemplate()
    {
        ChallengeTemplate newChallengeTemplate = new()
        {
            Title = Challenge.Title,
            Description = Challenge.Description,
            Measurement = Challenge.Measurement,
            IndividualGoal = Challenge.IndividualGoal,
            GoalMeasurements = IsDailyGoal ? [.. Challenge.GoalMeasurements] : [],
            ActivityTypes = [.. Challenge.ActivityTypes],
            IsPrivate = Challenge.IsPrivate,
            Created = DateTimeOffset.Now,
            CreatedById = Challenge.CreatedBy,
        };
        await ChallengeService.CreateChallengeTemplateAsync(newChallengeTemplate);
        Templates = [.. await ChallengeService.GetChallengeTemplatesAsync(Athlete.Id)];

        foreach (ChallengeTemplate challengeTemplate in Templates)
        {
            TemplatesSelectedForDeletion[challengeTemplate.Id] = false;
        }
    }

    private void ResetChallengeGroupName()
    {
        ChallengeGroupName = string.Empty;
    }

    private void LoadSelectedChallengeGroup(object? value)
    {
        if (value is not null && int.TryParse(value.ToString(), out int index) && index < ChallengeGroups.Count)
        {
            LoadChallengeGroup(ChallengeGroups[index]);
        }
    }

    private void LoadChallengeGroup(ChallengeGroup challengeGroup)
    {
        foreach (Athlete member in challengeGroup.Members ?? [])
        {
            if (Challenge.InvitedAthletes.Any(a => a.Id == member.Id)) continue;
            Challenge.InvitedAthletes.Add(member);
        }
    }

    private void DeleteChallengeGroups()
    {
        int[] keysToDelete = [.. ChallengeGroupsSelectedForDeletion.Where(t => t.Value).Select(t => t.Key)];
        foreach (int key in keysToDelete)
        {
            _ = DeleteChallengeGroup(key);
            ChallengeGroupsSelectedForDeletion.Remove(key);
        }
    }

    private async Task DeleteChallengeGroup(int groupId)
    {
        await ChallengeService.DeleteChallengeGroupAsync(groupId);
        ChallengeGroups = [.. await ChallengeService.GetChallengeGroupsAsync(Athlete.Id)];
    }

    private async Task CreateChallengeGroup()
    {
        await ChallengeService.CreateChallengeGroupAsync(
            new ChallengeGroup
            {
                Created = DateTimeOffset.Now,
                Name = ChallengeGroupName,
                CreatedById = Athlete.Id,
                Members = Challenge.InvitedAthletes,
            });
        ChallengeGroups = [.. await ChallengeService.GetChallengeGroupsAsync(Athlete.Id)];

        foreach (ChallengeGroup challengeGroup in ChallengeGroups)
        {
            ChallengeGroupsSelectedForDeletion[challengeGroup.Id] = false;
        }
    }
    
    protected override void OnParametersSet()
    {
        if (EditChallenge != null)
        {
            if (EditChallenge.Athletes is null) throw new Exception("Athletes not initialized");

            if (ReferenceEquals(_loadedChallenge, EditChallenge)) return;

            // Reloaded after a rejected save: keep what is typed, but restore what is now locked
            bool reloaded = _loadedChallenge?.Id == EditChallenge.Id;
            _loadedChallenge = EditChallenge;

            if (!reloaded)
            {
                Challenge.Title = EditChallenge.Title;
                Challenge.Description = EditChallenge.Description;
                Challenge.IndividualGoal = EditChallenge.IndividualGoal;
                Challenge.IsPrivate = EditChallenge.IsPrivate;
                Challenge.CreatedBy = EditChallenge.CreatedById;
                Challenge.InvitedAthletes = EditChallenge.InvitedAthletes?.ToList() ?? [];
            }

            if (!reloaded || IsLocked)
            {
                Challenge.Start = EditChallenge.StartDate;
                Challenge.End = EditChallenge.EndDate;
                Challenge.TimeZoneId = EditChallenge.TimeZoneId;
                Challenge.ActivityTypes = EditChallenge.ActivityTypes.ToList();
            }

            Challenge.Measurement = EditChallenge.Measurement;
            Challenge.GoalMeasurements = [.. EditChallenge.GoalMeasurements];
        }
        else
        {
            Challenge = new ChallengeFormModel
            {
                Start = Today,
                End = Today.AddMonths(1),
                TimeZoneId = BrowserTimeZoneId,
                CreatedBy = Athlete.Id,
                IndividualGoal = null,
            };
        }
    }

    private void OnMeasurementChanged()
    {
        if (IsDailyGoal && Challenge.GoalMeasurements.Count == 0)
            Challenge.GoalMeasurements = [ChallengeMeasurement.Time];

        RemoveTypesWithoutDistance();
    }

    private void SetGoalMeasurement(ChallengeMeasurement measurement, bool selected)
    {
        Challenge.GoalMeasurements =
        [
            .. GoalMeasurementOptions.Where(
                m => m == measurement ? selected : Challenge.GoalMeasurements.Contains(m)),
        ];

        RemoveTypesWithoutDistance();
    }

    private void RemoveTypesWithoutDistance()
    {
        if (NeedsDistance) Challenge.ActivityTypes = [.. Challenge.ActivityTypes.Where(t => t.HasDistance())];
    }

    private async Task<IEnumerable<Athlete>> SearchAthletes(string searchText)
    {
        AthleteFilter filter = new()
        {
            SearchText = searchText,
            NotIn = Challenge.InvitedAthletes.Select(a => a.Id).Append(Athlete.Id),
        };

        Athlete[] result = await AthleteService.GetAthletesAsync(filter, new Paging(MaximumSuggestions));

        return result;
    }

    private async Task DeselectActivityType(ActivityType item)
    {
        if (_dropdownSearchRefActivityTypes is null) return;

        await _dropdownSearchRefActivityTypes.DeselectItemAsync(item);
    }


    private async Task DeselectAthlete(Athlete item)
    {
        if (_dropdownSearchRefAthletes is null) return;

        await _dropdownSearchRefAthletes.DeselectItemAsync(item);
    }

    private async Task SubmitForm()
    {
        if (IsDailyGoal && Challenge.GoalMeasurements.Count == 0) return;

        OnSubmit?.Invoke(Challenge);

        if (OnSubmitAsync != null) await OnSubmitAsync(Challenge);
    }

    private async Task Cancel()
    {
        OnCancel?.Invoke();

        if (OnCancelAsync != null) await OnCancelAsync();
    }
}

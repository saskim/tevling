using Microsoft.JSInterop;

namespace Tevling.Pages;

public partial class EditChallenge : ComponentBase
{
    [Inject] private IAuthenticationService AuthenticationService { get; set; } = null!;
    [Inject] private IChallengeService ChallengeService { get; set; } = null!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = null!;

    [Parameter] public int Id { get; set; }

    private Athlete _athlete = default!;
    private Challenge[] _challenges = [];
    private Challenge? Challenge { get; set; }
    private bool _rejectedAsLocked;

    protected override async Task OnInitializedAsync()
    {
        _athlete = await AuthenticationService.GetCurrentAthleteAsync();
    }

    protected override async Task OnParametersSetAsync()
    {
        Challenge? challenge = await ChallengeService.GetChallengeByIdAsync(Id);

        // Navigating to another challenge reuses the page, so nothing from the previous one may remain
        if (challenge?.Id != Challenge?.Id) _rejectedAsLocked = false;
        Challenge = challenge?.CreatedById == _athlete.Id ? challenge : null;
    }

    private async Task OnSubmit(ChallengeFormModel challenge)
    {
        // Id follows the address and may point to another challenge than the one being saved
        int challengeId = Challenge!.Id;

        try
        {
            await ChallengeService.UpdateChallengeAsync(challengeId, challenge);
        }
        catch (InvalidOperationException)
        {
            // Someone may have joined since the page was opened, which locks some of the fields
            Challenge? current = await ChallengeService.GetChallengeByIdAsync(challengeId);
            if (current?.CreatedById != _athlete.Id) throw;
            if (current is not { Athletes.Count: > 0 } && current is not { Goals.Count: > 0 }) throw;

            Challenge = current;
            _rejectedAsLocked = true;
            // The form calls this as a plain delegate, so the page is not redrawn by itself
            StateHasChanged();
            return;
        }

        await GoBack();
    }

    private async Task OnCancel()
    {
        await GoBack();
    }

    private async Task GoBack()
    {
        await JSRuntime.InvokeVoidAsync("history.go", -1);
    }
}

namespace System.Web.UI.WebControls;

public enum WizardStepType { Auto, Start, Step, Finish, Complete }

public class WizardNavigationEventArgs : EventArgs
{
    public int CurrentStepIndex { get; set; }
    public int NextStepIndex { get; set; }
    public bool Cancel { get; set; }
}

public delegate void WizardNavigationEventHandler(object source, WizardNavigationEventArgs e);

/// <summary>A step of a <see cref="Wizard"/>; its children are the step content.</summary>
public class WizardStep : Control, INamingContainer
{
    public string Title { get; set; } = "";
    public WizardStepType StepType { get; set; } = WizardStepType.Auto;
    public bool AllowReturn { get; set; } = true;
}

/// <summary>
/// Multi-step wizard control. Mirrors <c>System.Web.UI.WebControls.Wizard</c>:
/// steps are <see cref="WizardStep"/> children; navigation raises
/// NextButtonClick/PreviousButtonClick/FinishButtonClick and moves between
/// steps unless cancelled.
/// </summary>
public class Wizard : WebControl, INamingContainer, IPostBackEventHandler
{
    public IReadOnlyList<WizardStep> WizardSteps =>
        ChildrenSnapshot().OfType<WizardStep>().ToList();

    public int ActiveStepIndex
    {
        get => ViewState["ActiveStepIndex"] is int i ? i : 0;
        set => ViewState["ActiveStepIndex"] = value;
    }

    public WizardStep ActiveStep
    {
        get
        {
            var steps = WizardSteps;
            if (steps.Count == 0) return null;
            var index = Math.Min(Math.Max(0, ActiveStepIndex), steps.Count - 1);
            return steps[index];
        }
    }

    public string StepNextButtonText { get; set; } = "Next";
    public string StepPreviousButtonText { get; set; } = "Previous";
    public string FinishButtonText { get; set; } = "Finish";

    public event WizardNavigationEventHandler NextButtonClick;
    public event WizardNavigationEventHandler PreviousButtonClick;
    public event WizardNavigationEventHandler FinishButtonClick;

    protected override string TagName => "div";

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag(TagName);

        var steps = WizardSteps;
        if (steps.Count > 0)
        {
            var index = Math.Min(Math.Max(0, ActiveStepIndex), steps.Count - 1);

            writer.AddAttribute("class", "wizard-title");
            writer.RenderBeginTag("div");
            writer.WriteEncodedText(steps[index].Title ?? "");
            writer.RenderEndTag();

            steps[index].RenderControl(writer);

            RenderNavigation(writer, steps, index);
        }

        writer.RenderEndTag();
    }

    private void RenderNavigation(HtmlTextWriter writer, IReadOnlyList<WizardStep> steps, int index)
    {
        writer.AddAttribute("class", "wizard-nav");
        writer.RenderBeginTag("div");

        if (index > 0)
            RenderNavButton(writer, StepPreviousButtonText, "Previous");

        if (index < steps.Count - 1)
        {
            RenderNavButton(writer, StepNextButtonText, "Next");
        }
        else
        {
            var hasComplete = steps.Any(s => s.StepType == WizardStepType.Complete);
            if (!hasComplete) RenderNavButton(writer, FinishButtonText, "Finish");
        }

        writer.RenderEndTag();
    }

    private void RenderNavButton(HtmlTextWriter writer, string text, string command)
    {
        writer.AddAttribute("type", "button");
        writer.AddAttribute("value", text);
        writer.AddAttribute("onclick", $"__doPostBack('{UniqueID}','{command}');return false;");
        writer.RenderSelfClosingTag("input");
        writer.Write(" ");
    }

    void IPostBackEventHandler.RaisePostBackEvent(string eventArgument) => Navigate(eventArgument);

    protected internal override bool OnBubbleEvent(object source, EventArgs args)
    {
        if (args is not CommandEventArgs commandArgs) return false;
        Navigate(commandArgs.CommandName);
        return true;
    }

    private void Navigate(string command)
    {
        var steps = WizardSteps;
        if (steps.Count == 0) return;

        var index = Math.Min(Math.Max(0, ActiveStepIndex), steps.Count - 1);
        var navArgs = new WizardNavigationEventArgs
        {
            CurrentStepIndex = index,
            NextStepIndex = index,
        };

        switch ((command ?? "").ToLowerInvariant())
        {
            case "next":
            case "stepnext":
                navArgs.NextStepIndex = Math.Min(index + 1, steps.Count - 1);
                NextButtonClick?.Invoke(this, navArgs);
                break;
            case "previous":
            case "stepprevious":
                navArgs.NextStepIndex = Math.Max(index - 1, 0);
                PreviousButtonClick?.Invoke(this, navArgs);
                break;
            case "finish":
                navArgs.NextStepIndex = steps.Count - 1;
                FinishButtonClick?.Invoke(this, navArgs);
                for (var i = 0; i < steps.Count; i++)
                {
                    if (steps[i].StepType == WizardStepType.Complete)
                    {
                        navArgs.NextStepIndex = i;
                        break;
                    }
                }
                break;
            default:
                return;
        }

        if (navArgs.Cancel) return;
        ActiveStepIndex = navArgs.NextStepIndex;
    }
}

using System.Globalization;

namespace System.Web.UI.WebControls;

/// <summary>Display mode of a validator.</summary>
public enum ValidatorDisplay { None, Dynamic, Static }

/// <summary>Display mode of a <see cref="ValidationSummary"/>.</summary>
public enum ValidationSummaryDisplayMode { BulletList, List, SingleParagraph }

/// <summary>Comparison operators for <see cref="CompareValidator"/>.</summary>
public enum ValidationCompareOperator
{
    Equal, NotEqual, GreaterThan, GreaterThanEqual, LessThan, LessThanEqual, DataTypeCheck
}

/// <summary>Data types understood by validators.</summary>
public enum ValidationDataType { String, Integer, Double, Date, Currency }

/// <summary>
/// Base class for validation controls. Mirrors
/// <c>System.Web.UI.WebControls.BaseValidator</c>.
/// </summary>
public abstract partial class BaseValidator : WebControl
{
    public string ControlToValidate
    {
        get => (string)ViewState["ControlToValidate"] ?? "";
        set => ViewState["ControlToValidate"] = value;
    }

    public string ValidationGroup
    {
        get => (string)ViewState["ValidationGroup"] ?? "";
        set => ViewState["ValidationGroup"] = value;
    }

    public string ErrorMessage
    {
        get => (string)ViewState["ErrorMessage"] ?? "";
        set => ViewState["ErrorMessage"] = value;
    }

    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;
    }

    public ValidatorDisplay Display
    {
        get => ViewState["Display"] is ValidatorDisplay d ? d : ValidatorDisplay.Static;
        set => ViewState["Display"] = value;
    }

    public bool IsValid { get; set; } = true;

    public bool EnableClientScript
    {
        get => ViewState["EnableClientScript"] is not bool b || b;
        set => ViewState["EnableClientScript"] = value;
    }

    public bool SetFocusOnError
    {
        get => ViewState["SetFocusOnError"] is bool b && b;
        set => ViewState["SetFocusOnError"] = value;
    }

    protected abstract bool EvaluateIsValid();

    /// <summary>Evaluates the validator and updates <see cref="IsValid"/>.</summary>
    public void Validate() => IsValid = EvaluateIsValid();

    /// <summary>Reads the value of the validated control server-side.</summary>
    protected string GetControlText()
    {
        var control = FindValidatedControl();
        return ControlValueReader.Read(control);
    }

    protected Control FindValidatedControl()
    {
        var control = Page?.FindControl(ControlToValidate);
        if (control == null)
            throw new HttpException(
                $"Validator '{ID}' could not find control '{ControlToValidate}'.");
        return control;
    }

    // ------------------------------------------------------------------
    // Rendering
    // ------------------------------------------------------------------

    protected internal override void OnPreRender(EventArgs e)
    {
        base.OnPreRender(e);
        if (EnableClientScript) RegisterClientScript();
    }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        // Validators render a plain span without the base attributes.
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        var display = IsValid ? Text : ErrorMessage;
        var visible = !IsValid || !string.IsNullOrEmpty(Text);

        writer.AddAttribute("id", ClientID);
        switch (Display)
        {
            case ValidatorDisplay.None:
                writer.AddAttribute("style", "display:none;");
                break;
            case ValidatorDisplay.Dynamic:
                writer.AddAttribute("style", visible ? "display:inline;" : "display:none;");
                break;
        }
        if (!ForeColor.IsEmpty) writer.AddStyleAttribute("color", ForeColor.ToHexString());

        writer.RenderBeginTag("span");
        if (!IsValid && SetFocusOnError)
            writer.Write($"<script>try {{ document.getElementById('{GetClientControlId()}').focus(); }} catch (e) {{ }}</script>");

        writer.WriteEncodedText(visible ? display : "");
        writer.RenderEndTag();

        RenderDynamicChildren(writer);
    }

    protected string GetClientControlId()
    {
        try { return FindValidatedControl()?.ClientID ?? ""; }
        catch (HttpException) { return ""; }
    }

    private void RegisterClientScript()
    {
        var clientScript = Page?.ClientScript;
        if (clientScript == null) return;

        clientScript.RegisterClientScriptBlock("WebFormsValidationLibrary", ValidationScriptLibrary);
        clientScript.RegisterClientScriptBlock("validator_" + ClientID,
            "WebForms_AddValidator(" + BuildClientDescriptor() + ");");
    }

    /// <summary>JSON-ish descriptor consumed by the client validation library.</summary>
    protected virtual string BuildClientDescriptor()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{{id:'{ClientID}',control:'{GetClientControlId()}',type:'{ClientValidatorType}',message:{ToJsString(ErrorMessage)},display:'{Display}',group:{ToJsString(ValidationGroup ?? "")}}}");
    }

    protected virtual string ClientValidatorType => "required";

    protected static string ToJsString(string value) =>
        "'" + (value ?? "").Replace("\\", "\\\\").Replace("'", "\\'").Replace("\r", "\\r").Replace("\n", "\\n") + "'";
}

/// <summary>Requires a value. Mirrors <c>RequiredFieldValidator</c>.</summary>
public class RequiredFieldValidator : BaseValidator
{
    public string InitialValue
    {
        get => (string)ViewState["InitialValue"] ?? "";
        set => ViewState["InitialValue"] = value;
    }

    protected override bool EvaluateIsValid()
    {
        var value = GetControlText();
        return !string.IsNullOrWhiteSpace(value) &&
               !string.Equals(value, InitialValue, StringComparison.Ordinal);
    }

    protected override string ClientValidatorType => "required";
}

/// <summary>Compares two values. Mirrors <c>CompareValidator</c>.</summary>
public class CompareValidator : BaseValidator
{
    public string ValueToCompare
    {
        get => (string)ViewState["ValueToCompare"] ?? "";
        set => ViewState["ValueToCompare"] = value;
    }

    public string ControlToCompare
    {
        get => (string)ViewState["ControlToCompare"] ?? "";
        set => ViewState["ControlToCompare"] = value;
    }

    public ValidationCompareOperator Operator
    {
        get => ViewState["Operator"] is ValidationCompareOperator o ? o : ValidationCompareOperator.Equal;
        set => ViewState["Operator"] = value;
    }

    public ValidationDataType Type
    {
        get => ViewState["Type"] is ValidationDataType t ? t : ValidationDataType.String;
        set => ViewState["Type"] = value;
    }

    protected override bool EvaluateIsValid()
    {
        var leftText = GetControlText();
        if (string.IsNullOrEmpty(leftText)) return true;

        var rightText = !string.IsNullOrEmpty(ControlToCompare)
            ? ControlValueReader.Read(FindControl(ControlToCompare))
            : ValueToCompare;

        return CompareValues(leftText, rightText, Operator, Type);
    }

    internal static bool CompareValues(string left, string right, ValidationCompareOperator op,
        ValidationDataType type)
    {
        if (op == ValidationCompareOperator.DataTypeCheck)
            return TryConvert(left, type, out _);

        if (!TryConvert(left, type, out var leftValue) ||
            !TryConvert(right, type, out var rightValue))
            return false;

        if (leftValue is IComparable comparable && leftValue.GetType() == rightValue.GetType())
        {
            var result = comparable.CompareTo(rightValue);
            return op switch
            {
                ValidationCompareOperator.Equal => result == 0,
                ValidationCompareOperator.NotEqual => result != 0,
                ValidationCompareOperator.GreaterThan => result > 0,
                ValidationCompareOperator.GreaterThanEqual => result >= 0,
                ValidationCompareOperator.LessThan => result < 0,
                ValidationCompareOperator.LessThanEqual => result <= 0,
                _ => false,
            };
        }

        return false;
    }

    internal static bool TryConvert(string text, ValidationDataType type, out object value)
    {
        value = null;
        try
        {
            value = type switch
            {
                ValidationDataType.String => text,
                ValidationDataType.Integer => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
                ValidationDataType.Double => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
                ValidationDataType.Currency => decimal.Parse(text, NumberStyles.Currency, CultureInfo.InvariantCulture),
                ValidationDataType.Date => DateTime.Parse(text, CultureInfo.InvariantCulture),
                _ => text,
            };
            return true;
        }
        catch (FormatException) { return false; }
        catch (OverflowException) { return false; }
    }

    protected override string ClientValidatorType => "compare";

    protected override string BuildClientDescriptor() =>
        $"{{id:'{ClientID}',control:'{GetClientControlId()}',type:'compare',message:{ToJsString(ErrorMessage)},display:'{Display}',group:{ToJsString(ValidationGroup ?? "")}," +
        $"op:'{Operator}',dataType:'{Type}',value:{ToJsString(ValueToCompare)},compareControl:'{(string.IsNullOrEmpty(ControlToCompare) ? "" : (FindControl(ControlToCompare)?.ClientID ?? ""))}'}}";
}

/// <summary>Validates a value range. Mirrors <c>RangeValidator</c>.</summary>
public class RangeValidator : BaseValidator
{
    public string MinimumValue
    {
        get => (string)ViewState["MinimumValue"] ?? "";
        set => ViewState["MinimumValue"] = value;
    }

    public string MaximumValue
    {
        get => (string)ViewState["MaximumValue"] ?? "";
        set => ViewState["MaximumValue"] = value;
    }

    public ValidationDataType Type
    {
        get => ViewState["Type"] is ValidationDataType t ? t : ValidationDataType.String;
        set => ViewState["Type"] = value;
    }

    protected override bool EvaluateIsValid()
    {
        var text = GetControlText();
        if (string.IsNullOrEmpty(text)) return true;

        return CompareValidator.TryConvert(text, Type, out var value) &&
               CompareValidator.TryConvert(MinimumValue, Type, out var min) &&
               CompareValidator.TryConvert(MaximumValue, Type, out var max) &&
               CompareValidator.CompareValues(text, MinimumValue, ValidationCompareOperator.GreaterThanEqual, Type) &&
               CompareValidator.CompareValues(text, MaximumValue, ValidationCompareOperator.LessThanEqual, Type) &&
               value != null && min != null && max != null;
    }

    protected override string ClientValidatorType => "range";

    protected override string BuildClientDescriptor() =>
        $"{{id:'{ClientID}',control:'{GetClientControlId()}',type:'range',message:{ToJsString(ErrorMessage)},display:'{Display}',group:{ToJsString(ValidationGroup ?? "")}," +
        $"dataType:'{Type}',min:{ToJsString(MinimumValue)},max:{ToJsString(MaximumValue)}}}";
}

/// <summary>Validates against a regular expression. Mirrors <c>RegularExpressionValidator</c>.</summary>
public class RegularExpressionValidator : BaseValidator
{
    public string ValidationExpression
    {
        get => (string)ViewState["ValidationExpression"] ?? "";
        set => ViewState["ValidationExpression"] = value;
    }

    protected override bool EvaluateIsValid()
    {
        var text = GetControlText();
        if (string.IsNullOrEmpty(text)) return true;

        try
        {
            return System.Text.RegularExpressions.Regex.IsMatch(text, ValidationExpression);
        }
        catch (ArgumentException ex)
        {
            throw new HttpException(
                $"Invalid regular expression in validator '{ID}': {ValidationExpression}", ex);
        }
    }

    protected override string ClientValidatorType => "regex";

    protected override string BuildClientDescriptor() =>
        $"{{id:'{ClientID}',control:'{GetClientControlId()}',type:'regex',message:{ToJsString(ErrorMessage)},display:'{Display}',group:{ToJsString(ValidationGroup ?? "")}," +
        $"pattern:{ToJsString(ValidationExpression)}}}";
}

public delegate void ServerValidateEventHandler(object source, ServerValidateEventArgs e);

public class ServerValidateEventArgs : EventArgs
{
    public ServerValidateEventArgs(string value, bool isValid)
    {
        Value = value;
        IsValid = isValid;
    }

    public string Value { get; }
    public bool IsValid { get; set; }
}

/// <summary>Validation with custom server/client logic. Mirrors <c>CustomValidator</c>.</summary>
public class CustomValidator : BaseValidator
{
    /// <summary>Client function name: function(value) returns boolean.</summary>
    public string ClientValidationFunction
    {
        get => (string)ViewState["ClientValidationFunction"] ?? "";
        set => ViewState["ClientValidationFunction"] = value;
    }

    public event ServerValidateEventHandler ServerValidate;

    protected override bool EvaluateIsValid()
    {
        var args = new ServerValidateEventArgs(GetControlText(), true);
        ServerValidate?.Invoke(this, args);
        return args.IsValid;
    }

    protected override string ClientValidatorType => "custom";

    protected override string BuildClientDescriptor() =>
        $"{{id:'{ClientID}',control:'{GetClientControlId()}',type:'custom',message:{ToJsString(ErrorMessage)},display:'{Display}',group:{ToJsString(ValidationGroup ?? "")}," +
        $"fn:{ToJsString(ClientValidationFunction)}}}";
}

/// <summary>Summarizes validation errors. Mirrors <c>ValidationSummary</c>.</summary>
public class ValidationSummary : WebControl
{
    public string HeaderText
    {
        get => (string)ViewState["HeaderText"] ?? "";
        set => ViewState["HeaderText"] = value;
    }

    public string ValidationGroup
    {
        get => (string)ViewState["ValidationGroup"] ?? "";
        set => ViewState["ValidationGroup"] = value;
    }

    public bool ShowSummary
    {
        get => ViewState["ShowSummary"] is not bool b || b;
        set => ViewState["ShowSummary"] = value;
    }

    public ValidationSummaryDisplayMode DisplayMode
    {
        get => ViewState["DisplayMode"] is ValidationSummaryDisplayMode m ? m : ValidationSummaryDisplayMode.BulletList;
        set => ViewState["DisplayMode"] = value;
    }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        // Rendered as a plain container.
    }

    protected internal override void OnPreRender(EventArgs e)
    {
        base.OnPreRender(e);
        Page?.ClientScript.RegisterClientScriptBlock("WebFormsValidationLibrary",
            BaseValidator.ValidationScriptLibraryPublic);
        Page?.ClientScript.RegisterClientScriptBlock("WebFormsValidationSummary",
            $"WebForms_AddSummary('{ClientID}', {BaseValidator.ToJsStringPublic(HeaderText)}, {BaseValidator.ToJsStringPublic(ValidationGroup ?? "")}, '{DisplayMode}');");
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        writer.AddAttribute("id", ClientID);
        writer.RenderBeginTag("span");

        if (ShowSummary && Page != null && !Page.IsValid)
        {
            if (!string.IsNullOrEmpty(HeaderText))
            {
                writer.RenderBeginTag("strong");
                writer.WriteEncodedText(HeaderText);
                writer.RenderEndTag();
            }

            var messages = CollectInvalid().Select(v => v.ErrorMessage ?? "").ToList();
            switch (DisplayMode)
            {
                case ValidationSummaryDisplayMode.SingleParagraph:
                    writer.WriteEncodedText(string.Join(" ", messages));
                    break;
                case ValidationSummaryDisplayMode.List:
                    for (var i = 0; i < messages.Count; i++)
                    {
                        if (i > 0) writer.Write("<br />");
                        writer.WriteEncodedText(messages[i]);
                    }
                    break;
                default:
                    writer.RenderBeginTag("ul");
                    foreach (var message in messages)
                    {
                        writer.RenderBeginTag("li");
                        writer.WriteEncodedText(message);
                        writer.RenderEndTag();
                    }
                    writer.RenderEndTag();
                    break;
            }
        }

        writer.RenderEndTag();
        RenderDynamicChildren(writer);
    }

    private IEnumerable<BaseValidator> CollectInvalid()
    {
        if (Page == null) yield break;

        var stack = new Stack<Control>();
        stack.Push(Page);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is BaseValidator validator && !validator.IsValid &&
                string.Equals(validator.ValidationGroup ?? "", ValidationGroup ?? "",
                    StringComparison.OrdinalIgnoreCase))
                yield return validator;
            foreach (var child in current.ChildrenSnapshot()) stack.Push(child);
        }
    }
}

/// <summary>Reads the current value of a validated control.</summary>
internal static class ControlValueReader
{
    public static string Read(Control control)
    {
        return control switch
        {
            null => "",
            TextBox textBox => textBox.Text,
            HiddenField hidden => hidden.Value,
            ListControl list => list.SelectedValue ?? "",
            CheckBox checkBox => checkBox.Checked ? "true" : "",
            HtmlControls.HtmlInputControl input => input.Value,
            Label label => label.Text,
            Literal literal => literal.Text,
            _ => ControlPropertySetter.TryGetText(control),
        };
    }
}

public abstract partial class BaseValidator
{
    internal static string ValidationScriptLibraryPublic => ValidationScriptLibrary;
    internal static string ToJsStringPublic(string value) => ToJsString(value);
}

/// <summary>Client-side validation library shared by all validators.</summary>
public abstract partial class BaseValidator
{
    internal const string ValidationScriptLibrary = @"
<script type=""text/javascript"">
//<![CDATA[
window.__wfValidators = [];
window.__wfSummaries = [];
function WebForms_AddValidator(v) {
    for (var i = 0; i < window.__wfValidators.length; i++)
        if (window.__wfValidators[i].id == v.id) { window.__wfValidators[i] = v; return; }
    window.__wfValidators.push(v);
}
function WebForms_AddSummary(id, header, group, mode) {
    var s = { id: id, header: header, group: group || '', mode: mode || 'BulletList' };
    for (var i = 0; i < window.__wfSummaries.length; i++)
        if (window.__wfSummaries[i].id == id) { window.__wfSummaries[i] = s; return; }
    window.__wfSummaries.push(s);
}
function WebForms_GetValue(id) {
    var el = document.getElementById(id);
    if (!el) return '';
    if (el.type == 'checkbox' || el.type == 'radio') return el.checked ? 'true' : '';
    return el.value;
}
function WebForms_Convert(value, dataType) {
    if (dataType == 'Integer') return parseInt(value, 10);
    if (dataType == 'Double' || dataType == 'Currency') return parseFloat(value);
    if (dataType == 'Date') return new Date(value).getTime();
    return value;
}
function Page_ClientValidate(group) {
    group = group || '';
    var ok = true, messages = [];
    for (var i = 0; i < window.__wfValidators.length; i++) {
        var v = window.__wfValidators[i];
        if ((v.group || '') != group) continue;
        var value = WebForms_GetValue(v.control);
        var valid = true;
        if (v.type == 'required') {
            valid = value.replace(/^\s+|\s+$/g, '').length > 0;
        } else if (v.type == 'compare') {
            if (value.length == 0) { valid = true; }
            else {
                var other = v.compareControl ? WebForms_GetValue(v.compareControl) : v.value;
                var a = WebForms_Convert(value, v.dataType), b = WebForms_Convert(other, v.dataType);
                if (v.op == 'Equal') valid = a == b;
                else if (v.op == 'NotEqual') valid = a != b;
                else if (v.op == 'GreaterThan') valid = a > b;
                else if (v.op == 'GreaterThanEqual') valid = a >= b;
                else if (v.op == 'LessThan') valid = a < b;
                else if (v.op == 'LessThanEqual') valid = a <= b;
                else valid = !isNaN(a);
            }
        } else if (v.type == 'range') {
            if (value.length == 0) { valid = true; }
            else {
                var n = WebForms_Convert(value, v.dataType),
                    min = WebForms_Convert(v.min, v.dataType),
                    max = WebForms_Convert(v.max, v.dataType);
                valid = !isNaN(n) && n >= min && n <= max;
            }
        } else if (v.type == 'regex') {
            valid = value.length == 0 || new RegExp(v.pattern).test(value);
        } else if (v.type == 'custom') {
            valid = (typeof window[v.fn] === 'function') ? !!window[v.fn](value) : true;
        }
        var el = document.getElementById(v.id);
        if (el) el.style.display = (valid && v.display == 'Dynamic') ? 'none' : (v.display == 'None' ? 'none' : '');
        if (!valid) { ok = false; messages.push(v.message); }
    }
    for (var s = 0; s < window.__wfSummaries.length; s++) {
        var summary = window.__wfSummaries[s], host = document.getElementById(summary.id);
        if (!host) continue;
        if ((summary.group || '') != group) continue;
        var html = '';
        if (messages.length > 0) {
            if (summary.header) html += '<strong>' + summary.header + '</strong>';
            if (summary.mode == 'SingleParagraph') {
                html += messages.join(' ');
            } else if (summary.mode == 'List') {
                html += messages.join('<br />');
            } else {
                html += '<ul><li>' + messages.join('</li><li>') + '</li></ul>';
            }
        }
        host.innerHTML = html;
    }
    return ok;
}
//]]>
</script>
";
}

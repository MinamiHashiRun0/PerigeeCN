using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

if (args.Length != 2) throw new ArgumentException("Localize <ICE> <generated-source-directory>");
var root = Path.GetFullPath(args[0]);
var dest = Path.GetFullPath(args[1]);
if (!File.Exists(Path.Combine(root,"ICE.cs")) || dest.Equals(root,StringComparison.OrdinalIgnoreCase)
    || dest.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Use a separate output directory outside ICE");
var files = Directory.EnumerateFiles(root,"*.cs",SearchOption.AllDirectories)
    .Select(f => Path.GetRelativePath(root,f)).Where(f => !f.Split(Path.DirectorySeparatorChar).Any(x=>x is "obj" or "bin")).ToHashSet();
if (Directory.Exists(dest) && Directory.EnumerateFiles(dest,"*.cs",SearchOption.AllDirectories).Any(f=>!files.Contains(Path.GetRelativePath(dest,f))))
    throw new IOException("Stale generated sources. Use an empty output directory.");
var tr = new Localizer();
int changed=0;
foreach (var rel in files.Order())
{
    var text = File.ReadAllText(Path.Combine(root,rel));
    var path = Path.Combine(dest,rel);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    tr.FileName = rel;
    var input = CSharpSyntaxTree.ParseText(text);
    var result = tr.Visit(input.GetRoot()).ToFullString();
    if (text!=result)
    {
        changed++;
        var errors = CSharpSyntaxTree.ParseText(result).GetDiagnostics().Where(d=>d.Severity==DiagnosticSeverity.Error).ToList();
        if (errors.Count!=0) throw new InvalidDataException(rel+": "+string.Join("; ",errors));
    }
    if (!File.Exists(path) || File.ReadAllText(path)!=result) File.WriteAllText(path,result,new UTF8Encoding(false));
}
File.WriteAllLines(Path.Combine(dest,"unmatched.tsv"),tr.Unmatched);
Console.WriteLine($"CN: {changed}/{files.Count} source files, {tr.Static} static + {tr.Dynamic} dynamic replacements, {tr.Unmatched.Count} unmatched direct UI expressions");

sealed class Localizer : CSharpSyntaxRewriter
{
    public string FileName="";
    public int Static, Dynamic;
    public List<string> Unmatched = new();
    readonly Dictionary<string,string> table = new();
    static readonly Regex slot = new(@"\{(\d+)(?::num)?\}");
    static string Norm(string s)=>slot.Replace(s,"{$1}");
    public Localizer()
    {
        using var doc=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Perigee_zh-CN.json")));
        foreach (var e in doc.RootElement.GetProperty("entries").EnumerateObject()) table[e.Name]=e.Value.GetProperty("translation").GetString()!;
        foreach (var p in doc.RootElement.GetProperty("patterns").EnumerateArray())
            table.TryAdd(Norm(p.GetProperty("template").GetString()!),Norm(p.GetProperty("translation").GetString()!));
        using var extra=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Supplement.json")));
        foreach (var pair in extra.RootElement.EnumerateObject()) table[pair.Name]=pair.Value.GetString()!;
    }

    // Only change direct display positions. Strings used as popup IDs, lookup keys, commands,
    // game data, IPC names, comparisons, and user-entered values never go through the table.
    public override SyntaxNode? VisitArgument(ArgumentSyntax arg)
    {
        if (arg.Parent is not ArgumentListSyntax list || list.Parent is not InvocationExpressionSyntax call) return base.VisitArgument(arg);
        var i=list.Arguments.IndexOf(arg);
        var name=call.Expression.ToString();
        bool label=false;
        bool match=name switch
        {
            "ImGuiEx.IconWithTooltip" or "ImGui_Ice.IconWithTooltip" or "ImGui.InputTextWithHint" => i==1,
            "ImGui_Ice.DrawRankButton" or "DrawImageTabButton" => i==0,
            "DrawGoldGroup" or "Row" when FileName.EndsWith("OverlayWindow_GoldProgress.cs") => i==0,
            "ScoreInfo" when FileName.EndsWith("Window_ExternalDetails.cs") => i==1,
            "ImGui_Ice.Draw_XPBar" when FileName.EndsWith("OverlayWindow.cs") => i==3,
            "Toggle" when FileName.Contains("Settings_Misc") => i is 0 or 5,
            "ImGui.Combo" => label = i==0,
            "ImGui.Button" or "ImGui.SmallButton" or "ImGui.Checkbox" or "ImGui.Selectable" or "ImGui.RadioButton" or
            "ImGui.BeginTabItem" or "ImGui.BeginCombo" or "ImGui.CollapsingHeader" or "ImGui.MenuItem" or "ImGui.BeginMenu" or
            "ImGui.InputInt" or "ImGui.InputUInt" or "ImGui.InputText" or "ImGui.SliderInt" or "ImGui.SliderUInt" or
            "ImGui.SliderFloat" or "ImGui.DragFloat" or "ImGui.DragInt" or "ImGui.ColorEdit4" => label = i==0,
            "ImGui.Text" or "ImGui.TextWrapped" or "ImGui.TextDisabled" or "ImGui.TextUnformatted" or "ImGui.BulletText" or
            "ImGui.SetTooltip" or "ImGui.CalcTextSize" or "ImGui.TableSetupColumn" or "ImGui.TableHeader" or "ImGuiEx.HelpMarker" or
            "ImGui_Ice.Sidebar_CollaspableHeader" or "ImGui_Ice.Table_FullCenterText" => i==0,
            "ImGui.TextColored" or "ImGuiEx.IconWithText" or "ImGui_Ice.DrawSelectable_Image" or "ImGui_Ice.DrawSelectable_Icon" or
            "ImGui_Ice.SliderButton" or "ImGuiEx.IconButtonWithText" => i==1,
            "SetNames" => FileName.EndsWith("Mission_Table.cs"),
            _=>false
        };
        if (!match) return base.VisitArgument(arg);
        var expr = Render(arg.Expression,label);
        return expr==arg.Expression ? base.VisitArgument(arg) : arg.WithExpression(expr);
    }

    public override SyntaxNode? VisitExpressionElement(ExpressionElementSyntax node) =>
        FileName.EndsWith("GatherSettings.cs") && node.Ancestors().OfType<VariableDeclaratorSyntax>().FirstOrDefault()?.Identifier.Text is "RankLabels" or "MissionTypes"
            ? node.WithExpression(Render(node.Expression,false)) : base.VisitExpressionElement(node);

    public override SyntaxNode? VisitAssignmentExpression(AssignmentExpressionSyntax node) =>
        ((FileName.EndsWith("Mission_Setup.cs") || FileName.EndsWith("Cosmic_Agenda.cs")) && node.Left.ToString()=="modeType") ||
        ((FileName.EndsWith("Mission_Table.cs") || FileName.Contains("Settings_Misc")) && node.Left.ToString()=="Label") ||
        (FileName.EndsWith("OverlayUi.cs") && node.Left is ImplicitElementAccessSyntax)
            ? node.WithRight(Render(node.Right,false)) : base.VisitAssignmentExpression(node);
    public override SyntaxNode? VisitSwitchExpressionArm(SwitchExpressionArmSyntax arm) =>
        (FileName.EndsWith("Cosmic_Agenda.cs") && Method(arm)=="ModeSelectString") ||
        (FileName.EndsWith("OverlayWindow.cs") && arm.Pattern.ToString().StartsWith("ModeSelect.")) ||
        (Path.GetFileName(FileName),Method(arm)) is ("MainWindow.cs","HelpInfoText") or ("MoonChoice.cs","ModeName" or "Summary") or ("EnumDecoder.cs","PlaylistOptionString") or ("CosmicHelper.cs","GetJobName") ||
        FileName.EndsWith("Priority_Settings.cs") || (FileName.EndsWith("Character_Settings.cs") && arm.Ancestors().OfType<LocalFunctionStatementSyntax>().Any(f=>f.Identifier.Text=="GetSolverLabel"))
            ? arm.WithExpression(Render(arm.Expression,false)) : base.VisitSwitchExpressionArm(arm);

    static string? Method(SyntaxNode n)=>n.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text;
    public override SyntaxNode? VisitReturnStatement(ReturnStatementSyntax node) =>
        node.Expression is not null && (Path.GetFileName(FileName),Method(node)) is ("MechOps.cs" or "RedAlerts.cs","Short") or ("MoonChoice.cs","Summary")
            ? node.WithExpression(Render(node.Expression,false)) : base.VisitReturnStatement(node);
    public override SyntaxNode? VisitVariableDeclarator(VariableDeclaratorSyntax node) =>
        node.Initializer is {} init && ((FileName.EndsWith("MechOps.cs") && Method(node)=="Short" && node.Identifier.Text is "name" or "pilot" or "risk") ||
        (FileName.Contains("Settings_Misc") && node.Identifier.Text.EndsWith("Category")) ||
        (FileName.EndsWith("TravelSettings.cs") && node.Identifier.Text=="currentPos"))
            ? node.WithInitializer(init.WithValue(Render(init.Value,false))) : base.VisitVariableDeclarator(node);

    static string? Collect(ExpressionSyntax node,List<string> holes)
    {
        if(node is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.StringLiteralExpression)) return lit.Token.ValueText;
        if(node is BinaryExpressionSyntax sum && sum.IsKind(SyntaxKind.AddExpression))
        {
            var l=Collect(sum.Left,holes); var r=Collect(sum.Right,holes);
            return l==null || r==null ? null : l+r;
        }
        if(node is not InterpolatedStringExpressionSyntax s || s.StringStartToken.Text!="$\"") return null;
        var b=new StringBuilder();
        foreach(var part in s.Contents)
        {
            if(part is InterpolatedStringTextSyntax t) b.Append(t.TextToken.ValueText);
            else { b.Append('{').Append(holes.Count).Append('}'); holes.Add(part.ToString()); }
        }
        return b.ToString();
    }

    ExpressionSyntax Render(ExpressionSyntax e,bool label)
    {
        if (e is ConditionalExpressionSyntax cond) return cond.WithWhenTrue(Render(cond.WhenTrue,label)).WithWhenFalse(Render(cond.WhenFalse,label));
        if (e.ContainsDirectives) return e;
        var holes=new List<string>();
        var text=Collect(e,holes);
        if (text==null || text.StartsWith("##") || Regex.IsMatch(text,"[一-鿿]")) return e;
        int split=text.IndexOf("##",StringComparison.Ordinal);
        var key=split<0 ? text : text[..split];
        if (!table.TryGetValue(key,out var zh))
        {
            if (Regex.IsMatch(key,"[A-Za-z]{2,}")) Unmatched.Add($"{FileName}\t{e.GetLocation().GetLineSpan().StartLinePosition.Line+1}\t{JsonSerializer.Serialize(key)}");
            return e;
        }
        if (zh==key || zh.Contains("##")) return e;
        // ### resets ImGui's label hash. Retain the complete source ID and never duplicate a C# expression.
        if(label && !text.Contains("###"))
        {
            if(slot.IsMatch(key)) return e;
            zh+="###"+text;
        }
        else if(split>=0) zh+=text[split..];
        if(holes.Count==0) { Static++; return LiteralExpression(SyntaxKind.StringLiteralExpression,Literal(zh)).WithTriviaFrom(e); }
        if(!slot.Matches(zh).Select(m=>m.Groups[1].Value).SequenceEqual(Enumerable.Range(0,holes.Count).Select(n=>n.ToString())) ||
            slot.Replace(zh,"").IndexOfAny(['{','}'])>=0) return e;
        var code="$"+slot.Replace(Literal(zh).Text,m=>holes[int.Parse(m.Groups[1].Value)]);
        var result=ParseExpression(code);
        if(result.ContainsDiagnostics) throw new InvalidDataException(code);
        Dynamic++;
        return result.WithTriviaFrom(e);
    }
}

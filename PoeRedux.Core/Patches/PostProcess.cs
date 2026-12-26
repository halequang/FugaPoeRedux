using LibBundle3.Nodes;
using PoeRedux.Helpers;
using System.Text;

namespace PoeRedux.Patches;

/// <summary>
/// Turns off full-screen filters in shaders/postprocessuber.hlsl. Each filter runs under an "if" on its own
/// flag; the patch replaces the flag with 0. Each "if" occurs exactly once in both games (checked 18 Nov 2026).
/// </summary>
public class PostProcess : SwitchPatch
{
    public override string Id => "post-process";
    public override string Name => "Screen Filters";
    public override string Description => "No dark edges, blur or gray-out";

    public override IReadOnlyList<PatchSwitch> Switches { get; } =
    [
        new("vignette", "Dark screen edges", t => t.Replace("if( vignette_enable )", "if( 0 )", StringComparison.Ordinal)),
        new("depth_of_field", "Background blur", t => t.Replace("if ( dof_enable )", "if ( 0 )", StringComparison.Ordinal)),
        new("desaturation", "Gray-out", t => t.Replace("if( desaturation_enable )", "if( 0 )", StringComparison.Ordinal)),
    ];

    public override void Collect(DirectoryNode root, PatchPlan plan)
    {
        BeginParts();
        if (!OnSwitches.Any() || GameTree.FindFile(root, "shaders/postprocessuber.hlsl") is not { } shader)
            return;
        plan.Add(shader, bytes => Encoding.Latin1.GetBytes(ApplySwitches(Encoding.Latin1.GetString(bytes)))); // Latin1 keeps every byte
        LookForParts(plan, shader, Encoding.Latin1.GetString);
    }
}

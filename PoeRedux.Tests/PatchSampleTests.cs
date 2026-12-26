using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.Black;
using System.Text;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>
/// What each patch does to a short sample of its file format (PS-1). The samples are made up from what the patches and their comments
/// say about the formats, so these tests hold the edits in place; whether a real game file still looks like this is
/// for scripts/game-check.cs, and what it looks like in the game for docs/harness/play-check.md.
/// The PS rules are in docs/product/parts. Corpses, Unique Items, Monster Icons and the kept folders have tests of their own.
/// </summary>
public sealed class PatchSampleTests
{
    private const string Env = "metadata/environmentsettings/act1/coast.env";
    private const string Visibility = "shaders/minimap_visibility_pixel.hlsl", Blending = "shaders/minimap_blending_pixel.hlsl";
    private const string Filters = "shaders/postprocessuber.hlsl";
    private const string Stats = "metadata/statdescriptions/stat_descriptions.csd";

    private static byte[] Utf16(string text) => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)];

    // A raw string has the line breaks of this file; the game's text files have \r\n.
    private static string Lines(string text) => text.ReplaceLineEndings("\r\n");

    /// <summary>The bytes of the file after an Apply. A second Apply and a Restore are checked on the way (PS-2).</summary>
    private static byte[] Bytes(IPatch patch, string path, byte[] original)
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [path] = original });
        game.Apply(patch);
        var patched = game.Read(path)!;
        game.Apply(patch);
        Assert.Equal(patched, game.Read(path));
        game.Restore();
        Assert.Equal(original, game.Read(path));
        return patched;
    }

    /// <summary>The same for a UTF-16 file, which must keep exactly one byte order mark.</summary>
    private static string Patched(IPatch patch, string path, string original)
    {
        var bytes = Bytes(patch, path, Utf16(Lines(original)));
        Assert.Equal(Encoding.Unicode.GetPreamble(), bytes[..2]);
        var text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        Assert.False(text.StartsWith('\uFEFF'));
        return text;
    }

    private static T Only<T>(T patch, params string[] on) where T : SwitchPatch
    {
        Assert.Subset(patch.Switches.Select(s => s.Id).ToHashSet(), on.ToHashSet());
        patch.Off.UnionWith(patch.Switches.Select(s => s.Id));
        patch.Off.ExceptWith(on);
        return patch;
    }

    // ---- .env

    private const string Area = """
        {
          "fog": { "color": [1, 1, 1] },
          "screenspace_fog": { "density": 2 },
          "area": { "wind": 1 },
          "effect_spawner": { "name": "leaves" },
          "post_processing": { "exposure": 1.5 },
          "rain_intensity": 0.8,
          "clouds_intensity": 1.25
        }
        """;

    [Theory]
    [InlineData("fog", "\"fog\"", "\"xog\"")]
    [InlineData("screenspace_fog", "\"screenspace_fog\"", "\"xcreenspace_fog\"")]
    [InlineData("area", "\"area\"", "\"xrea\"")]
    [InlineData("effect_spawner", "\"effect_spawner\"", "\"xffect_spawner\"")]
    [InlineData("post_processing", "\"post_processing\"", "\"xost_processing\"")]
    [InlineData("rain_intensity", "\"rain_intensity\": 0.8,", "\"rain_intensity\": 0.0,")]
    [InlineData("clouds_intensity", "\"clouds_intensity\": 1.25", "\"clouds_intensity\": 0.0")]
    public void Each_switch_of_Environment_changes_only_its_own_key(string id, string from, string to) =>
        Assert.Equal(Lines(Area).Replace(from, to), Patched(Only(new EnvironmentLayers(), id), Env, Area));

    [Theory]
    [InlineData("directional_light")]
    [InlineData("player_light")]
    [InlineData("environment_mapping")]
    [InlineData("global_illumination")]
    public void Each_switch_of_Light_changes_only_its_own_key(string id)
    {
        const string lights = """
            {
              "directional_light": { "shadows_enabled": true },
              "player_light": { "intensity": 1 },
              "environment_mapping": { "file": "a.dds" },
              "global_illumination": { "use": true }
            }
            """;
        Assert.Equal(Lines(lights).Replace($"\"{id}\"", $"\"x{id[1..]}\""), Patched(Only(new Light(), id), Env, lights));
    }

    [Fact]
    public void Shadows_go_and_the_light_stays() =>
        Assert.Equal("{ \"directional_light\": { \"shadows_enabled\": false, \"cascades\": true } }",
            Patched(new Shadow(), Env, "{ \"directional_light\": { \"shadows_enabled\": true, \"cascades\": true } }"));

    [Fact]
    public void Three_patches_share_one_area_file()
    {
        const string text = "{ \"directional_light\": { \"shadows_enabled\": true }, \"fog\": {} }";
        using var game = new TestGame(new Dictionary<string, byte[]> { [Env] = Utf16(text) });

        game.Apply(new Shadow(), Only(new Light(), "directional_light"), Only(new EnvironmentLayers(), "fog"));

        Assert.Equal(Utf16("{ \"xirectional_light\": { \"shadows_enabled\": false }, \"xog\": {} }"), game.Read(Env));
    }

    // ---- .ot, .otc and .ui

    private const string Monster = """
        version 2
        Stats
        {
        	item_drop_slots = 1
        	other = 2
        }
        """;

    [Fact]
    public void Life_bars_add_two_stats() =>
        Assert.Equal(Lines(Monster).Replace("slots = 1\r\n", "slots = 1\r\n\tbase_maximum_energy_shield = 1\r\n\tbase_maximum_life = 1\r\n"),
            Patched(new MonsterHP(), "metadata/monsters/monster.ot", Monster));

    [Theory]
    [InlineData("Stats\r\n{\r\n\titem_drop_slots = 1\r\n\tbase_maximum_life = 1\r\n}")] // the game has it already
    [InlineData("Stats\r\n{\r\n\tother = 2\r\n}")]
    public void Life_bars_leave_a_file_without_their_place_alone(string text) =>
        Assert.Equal(text, Patched(new MonsterHP(), "metadata/monsters/monster.ot", text));

    private const string Character = "metadata/characters/character.ot";

    [Fact]
    public void Camera_adds_the_zoom_to_a_character_without_one() =>
        Assert.Equal("Positioned\r\n{\r\n\tteam = 1\r\n\ton_initial_position_set = {CreateCameraZoomNode(5000.0, 5000.0, 2.4);} \r\n\tb = 2\r\n}",
            Patched(new Camera(), Character, "Positioned\r\n{\r\n\tteam = 1\r\n\tb = 2\r\n}"));

    [Fact]
    public void Camera_replaces_a_zoom_that_is_there_and_keeps_the_other_calls() =>
        Assert.Equal("{\r\n\tteam = 1\r\n\ton_initial_position_set = {CreateCameraZoomNode(5000.0, 5000.0, 3.0);} \r\n\tx = { ClearCameraZoomNodes(); }\r\n}",
            Patched(new Camera { ZoomLevel = 3 }, Character, "{\r\n\tteam = 1\r\n\ty = {CreateCameraZoomNode(1.0, 2.0, 1.0);}\r\n\tx = { ClearCameraZoomNodes(); }\r\n}"));

    [Fact]
    public void Camera_writes_the_zoom_with_a_point_on_every_PC()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            Assert.Contains("5000.0, 5000.0, 2.4)", Patched(new Camera(), Character, "\tteam = 1\r\n"));
        }
        finally { Thread.CurrentThread.CurrentCulture = before; }
    }

    [Theory]
    [InlineData("a = { FaceCamera(); Play(); }", "a = {  Play(); }")]
    [InlineData("a = { camera_controller.CreateCameraPanNode( 1, Get( 2 ), (3) ) ; Play(); }", "a = {  Play(); }")] // brackets in brackets
    [InlineData("a = { Delay( 1.0, { ClearCameraPanNodes(); } ); }", "a = { Delay( 1.0, {  } ); }")]
    [InlineData("a = { SetCustomCameraSpeed(1);SetCustomCameraSpeed(2);RemoveCustomCameraSpeed(); }", "a = {  }")]
    [InlineData("a = { FaceCamera_angle = 1; }", "a = { FaceCamera_angle = 1; }")] // no call
    [InlineData("a = { b = FaceCamera( 1; }", "a = { b = FaceCamera( 1; }")] // never closed
    [InlineData("a = { CreateCameraRotationNode( 1 ); }", "a = { CreateCameraRotationNode( 1 ); }")] // rotation stays
    public void Camera_takes_out_the_calls_that_move_it(string from, string to)
    {
        Assert.Equal(to, Patched(new Camera(), "metadata/effects/boss.ot", from));
        Assert.Equal(to, Patched(new Camera(), "metadata/effects/boss.otc", from));
    }

    [Fact]
    public void The_loading_screen_hides_every_element_at_its_own_depth() =>
        Assert.Equal(Lines("""
            version 1
            begin Image picture
            	visible = false;
            	mouse_enabled = false;
            	texture = "a";
            	begin Label tip
            		visible = false;
            		mouse_enabled = false;
            	end
            end
            """), Patched(new LoadingScreen(), "metadata/ui/loadingstate/loading.ui", """
            version 1
            begin Image picture
            	texture = "a";
            	begin Label tip
            	end
            end
            """));

    // ---- .ao

    private const string Object = """
        version 2
        AttachedAnimatedObject
        {
        	attached_object = "root Metadata/ash.ao"
        }
        client
        {
        	ClientAnimationController
        	{
        		skeleton = "a.ast"
        	}
        	ParticleEffects
        	{
        		// a brace in a comment }
        		effect = "a } b.pet"
        	}
        	SoundEvents
        	{
        		animations = '[{"name":"x"}]'
        	}
        	SkinMesh {}
        }
        """;

    // Each named block of Object as an empty one, by its first and last line.
    private static string Emptied(params string[] blocks)
    {
        var text = Lines(Object);
        foreach (var block in blocks)
        {
            var from = text.IndexOf("\t" + block + "\r\n", StringComparison.Ordinal) + 1;
            text = text[..from] + block + " {}" + text[(text.IndexOf("\r\n\t}", from, StringComparison.Ordinal) + 4)..];
        }
        return text;
    }

    [Fact]
    public void Effects_empty_what_draws_effects_and_keep_the_model() =>
        Assert.Equal(Emptied("ParticleEffects"), Patched(new Effects(), "metadata/monsters/a/fx.ao", Object));

    [Fact]
    public void Microtransactions_do_the_same_to_shop_objects() =>
        Assert.Equal(Emptied("ParticleEffects"), Patched(new Mtx(), "metadata/effects/microtransactions/aura/fx.ao", Object));

    [Fact]
    public void Delirium_empties_the_fog_and_what_it_spawns()
    {
        var text = Patched(new Delirium(), "metadata/effects/environment/league_affliction/fogattachment.ao", Object);

        Assert.Equal(Emptied("SoundEvents").Replace("\r\n\tattached_object = \"root Metadata/ash.ao\"\r\n", ""), text);
    }

    [Fact]
    public void Black_Screen_keeps_only_the_model_of_an_object()
    {
        foreach (var path in new[] { "art/models/a.ao", "metadata/monsters/a.aoc" })
            Assert.Equal(Emptied("ParticleEffects", "SoundEvents"), Patched(new Aoc(), path, Object));
    }

    // ---- .epk, .pet, .trl and .mat

    [Theory]
    [InlineData("metadata/effects/spells/a.pet", "0")]
    [InlineData("metadata/effects/spells/a.trl", "0")]
    public void Particles_leave_the_empty_file_of_the_game(string path, string expected) =>
        Assert.Equal(expected, Patched(new Particles(), path, "3\r\nemitter"));

    [Fact]
    public void Effect_packs_become_empty()
    {
        Assert.Equal("", Patched(new Effects(), "metadata/effects/spells/a.epk", "version 1\r\nEffect"));
        Assert.Equal("", Patched(new Mtx(), "metadata/effects/microtransactions/a.epk", "version 1\r\nEffect"));
    }

    // ---- .fxgraph

    [Fact]
    public void The_Atlas_fog_loses_its_nodes_and_links() =>
        Assert.Equal("{ \"version\": 3, \"nodes\": [], \"links\": [], \"lighting\": [1] }",
            Patched(new AtlasFog(), "metadata/materials/environment/worldmap/worldmap_fogofwar.fxgraph",
                "{ \"version\": 3, \"nodes\": [ { \"a\": [1, [2]] }, { \"b\": 3 } ], \"links\": [ { \"src\": [0] } ], \"lighting\": [1] }"));

    // ---- .csd

    private const string Description = """
        no_description hidden_stat
        description
        	1 monster_damage
        	2
        		1|# "[Monster|Monsters] deal {0}% more" reminderstring A
        		#|-1 "Monsters deal {0}% less" negate 1
        	lang "German"
        	1
        		# "Monster {0}%"
        description
        	2 other_stat monster_damage
        	1
        		# # "Other {0}"
        """;

    // PoE 1 keeps the descriptions here. The one chosen line is not among the defaults of the patch.
    private static ColorMods Coloring(bool on)
    {
        var patch = new ColorMods(PoeGame.PoE1);
        patch.Choices.Clear();
        patch.Choices["monster_damage"] = patch.DefaultChoice("monster_damage") with { Enabled = on };
        return patch;
    }

    [Fact]
    public void Color_Mods_color_one_line_in_every_language()
    {
        var text = Patched(Coloring(true), Stats, Description);

        var color = System.Text.RegularExpressions.Regex.Match(text, "<rgb\\([0-9, ]+\\)>").Value;
        Assert.NotEqual("", color);
        Assert.Equal(Lines(Description)
            .Replace("\"[Monster|Monsters] deal {0}% more\"", $"\"{color}{{{{[Monster|Monsters] deal {{0}}% more}}}}\"")
            .Replace("\"Monsters deal {0}% less\"", $"\"{color}{{{{Monsters deal {{0}}% less}}}}\"")
            .Replace("\"Monster {0}%\"", $"\"{color}{{{{Monster {{0}}%}}}}\""), text);
    }

    [Fact]
    public void Color_Mods_replace_a_style_of_the_game()
    {
        var text = Patched(Coloring(true), Stats, "description\r\n\t1 monster_damage\r\n\t1\r\n\t\t# \"<enchanted>{{Damage}}\"\r\n");

        Assert.Matches("\\t\\t# \"<rgb\\([0-9, ]+\\)>\\{\\{Damage\\}\\}\"\\r\\n", text);
        Assert.DoesNotContain("enchanted", text);
    }

    // ---- .hlsl

    [Theory]
    [InlineData("vignette", "if( vignette_enable )", "if( 0 )")]
    [InlineData("depth_of_field", "if ( dof_enable )", "if ( 0 )")]
    [InlineData("desaturation", "if( desaturation_enable )", "if( 0 )")]
    public void Each_screen_filter_goes_by_itself(string id, string from, string to)
    {
        const string shader = "if( vignette_enable )\n\ta();\nif ( dof_enable )\n\tb();\nif( desaturation_enable )\n\tc();\n";
        Assert.Equal(shader.Replace(from, to), Encoding.UTF8.GetString(Bytes(Only(new PostProcess(), id), Filters, TestGame.Text(shader))));
    }

    private const string Revealed = "\tif(a)\n\t\tres_color = float4(1.0f, 0.0f, 0.0f, 1.0f);\n\treturn res_color;\n";
    private const string Colors = "walkability_map_color = lerp(walkability_map_color * float4(1, 1, 1, visibility), float4(0, 0, 1, 1), pow(saturate(unexplored_edge), 2));\n"
        + "float4 walkable_color = float4(0, 0, 0, 0);\nfloat4 walkability_map_color = lerp(walkable_color, float4(1, 1, 1, 1), walkable_to_edge_ratio);\n";

    [Fact]
    public void The_minimap_gets_a_floor_after_the_if() =>
        Assert.Equal(Revealed.Replace("1.0f);\n", "1.0f);\n\tres_color = max(res_color, 0.18f);\n"),
            Encoding.UTF8.GetString(Bytes(new Minimap(), Visibility, TestGame.Text(Revealed))));

    [Fact]
    public void The_minimap_gets_its_colors() =>
        Assert.Equal("walkability_map_color = lerp(walkability_map_color * float4(1, 1, 1, visibility), float4(0.0f, 0.5f, 1.0f, 0.5f), 0.5f * pow(saturate(unexplored_edge), 2));\n"
            + "float4 walkable_color = float4(1.0f, 0.0f, 0.0f, 0.2f);\nfloat4 walkability_map_color = lerp(walkable_color, float4(0.0f, 0.0f, 12.0f, 1.0f), walkable_to_edge_ratio);\n",
            Encoding.UTF8.GetString(Bytes(new Minimap { BoundaryOpacity = 0.25, WalkableColor = new(255, 0, 0), WalkableOpacity = 0.2, EdgeColor = new(0, 0, 255), EdgeOpacity = 1 },
                Blending, TestGame.Text(Colors))));

    public static TheoryData<string, string> Shaders => new() { { Filters, "if( vignette_enable )\n" }, { Visibility, Revealed }, { Blending, Colors } };

    [Theory, MemberData(nameof(Shaders))]
    public void A_shader_keeps_the_bytes_that_are_not_ASCII(string path, string code) // PS-3
    {
        // A byte order mark of UTF-8, and a comment in UTF-8 and in an older encoding.
        byte[] start = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("// 50° ä "), 0xB0, 0xE4, (byte)'\n'];

        var bytes = Bytes(path == Filters ? new PostProcess() : new Minimap(), path, [.. start, .. TestGame.Text(code)]);

        Assert.Equal(start, bytes[..start.Length]);
        Assert.NotEqual(code, Encoding.UTF8.GetString(bytes, start.Length, bytes.Length - start.Length));
    }

    [Theory, InlineData(Filters), InlineData(Visibility), InlineData(Blending)]
    public void A_shader_in_which_nothing_is_found_is_not_changed(string path) // PS-3
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [path] = Encoding.UTF8.GetBytes("// 50°\n") });

        Assert.Equal(0, game.Apply(path == Filters ? new PostProcess() : new Minimap()).FilesWritten);
    }

    [Fact]
    public void Black_Screen_returns_nothing_from_the_functions_of_a_shader()
    {
        const string shader = "float4 A( int x )\n{\n\tif( x ) { return 1; }\n\treturn 2;\n}\nvoid B()\n{\n\tc = 1;\n}\nfloat C = 1;\n";
        Assert.Equal("float4 A( int x )\n{\n\treturn (float4)0;\n}\nvoid B()\n{ }\nfloat C = 1;\n",
            Encoding.UTF8.GetString(Bytes(new Hlsl(), "shaders/blur.hlsl", TestGame.Text(shader))));
        Assert.Equal(shader, Encoding.UTF8.GetString(Bytes(new Hlsl(), "shaders/other.hlsl", TestGame.Text(shader))));
    }

    // ---- .ffx and .env of Black Screen

    [Fact]
    public void Black_Screen_empties_the_code_of_a_fragment() =>
        Assert.Equal("FRAGMENT One\r\n\tin float a\r\n{{ }}\r\nFRAGMENT Two\r\n{{ }}\r\n",
            Patched(new Ffx(), "shaders/renderer/a.ffx", "FRAGMENT One\r\n\tin float a\r\n{{\r\n\ta = { 1 };\r\n}}\r\nFRAGMENT Two\r\n{{ b }}\r\n"));

    [Fact]
    public void Black_Screen_empties_the_parts_of_an_area() =>
        Assert.Equal("{ \"player_light\": {}, \"fog\": {}, \"rain_intensity\": 0.0, \"shadows_enabled\": false, \"camera\": { \"a\": 1 } }",
            Patched(new Env(), Env, "{ \"player_light\": { \"b\": { \"c\": 1 } }, \"fog\": { \"d\": 1 }, \"rain_intensity\": 1, \"shadows_enabled\": true, \"camera\": { \"a\": 1 } }"));
}

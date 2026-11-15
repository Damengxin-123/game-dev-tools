using Godot;

namespace GameDevTools;

/// <summary>固定米制间距的连续网格；用像素抗锯齿避免细线断裂和密集网格循环。</summary>
public partial class LevelGrid : Control
{
    /// <summary>网格专用材质，与对象和编辑覆盖层独立。</summary>
    private readonly ShaderMaterial _material = new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                render_mode unshaded;
                // 背景色、细网格色和每十格的主线颜色。
                uniform vec4 background_color : source_color;
                uniform vec4 minor_color : source_color;
                uniform vec4 major_color : source_color;
                // 文档米制间距在当前视口中的像素长度。
                uniform float spacing_px = 10.0;
                // 世界原点在画布局部坐标中的位置。
                uniform vec2 origin_px;
                // 网格显示开关，仅影响外观。
                uniform bool show_grid = true;
                // 插值后的画布局部坐标，随窗口缩放保持网格位置一致。
                varying vec2 local_position;
                // 传递局部顶点位置。
                void vertex() { local_position = VERTEX; }
                // 按像素覆盖率平滑连续线；小于像素的网格渐隐，不替换实际间距。
                float grid_line(vec2 position, float spacing, vec2 pixel_size) {
                    vec2 distance_to_line = abs(mod(position + spacing * 0.5, spacing) - spacing * 0.5);
                    vec2 coverage = 1.0 - smoothstep(vec2(0.0), pixel_size, distance_to_line);
                    vec2 visibility = smoothstep(vec2(1.0), vec2(3.0), vec2(spacing) / pixel_size);
                    return max(coverage.x * visibility.x, coverage.y * visibility.y);
                }
                // 同时显示文档间距的细格与十倍间距的主线，均固定在世界原点。
                void fragment() {
                    vec3 color = background_color.rgb;
                    if (show_grid) {
                        vec2 position = local_position - origin_px;
                        vec2 pixel_size = max(fwidth(local_position), vec2(0.0001));
                        color = mix(color, minor_color.rgb, grid_line(position, spacing_px, pixel_size));
                        color = mix(color, major_color.rgb, grid_line(position, spacing_px * 10.0, pixel_size));
                    }
                    COLOR = vec4(color, 1.0);
                }
                """
        }
    };

    /// <summary>网格不参与鼠标命中，使用独立着色器绘制。</summary>
    public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; Material = _material; }

    /// <summary>同步文档设置和视口变换，间距始终使用用户填写的米制值。</summary>
    public void Configure(DrawingSettings settings, float zoom, Vector2 origin)
    {
        var background = UiTheme.Color("input");
        _material.SetShaderParameter("background_color", background);
        _material.SetShaderParameter("minor_color", background.Lerp(UiTheme.Color("muted"), .38f));
        _material.SetShaderParameter("major_color", UiTheme.Color("muted"));
        _material.SetShaderParameter("spacing_px", (float)(settings.GridStep * zoom));
        _material.SetShaderParameter("origin_px", origin);
        _material.SetShaderParameter("show_grid", settings.Grid);
    }

    /// <summary>覆盖画布背景，缩放时不生成或遍历大量线段。</summary>
    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), Colors.White);
}

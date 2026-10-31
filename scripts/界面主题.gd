extends RefCounted
## 低计算量的界面主题工厂，颜色沿用 DesktopTool 的浅色蓝白风格。

## 构造统一的圆角控件背景。
func _box(color: Color, border: Color, radius: int = 7) -> StyleBoxFlat:
	var box := StyleBoxFlat.new()
	box.bg_color = color
	box.border_color = border
	box.set_border_width_all(1)
	box.set_corner_radius_all(radius)
	box.content_margin_left = 12
	box.content_margin_right = 12
	box.content_margin_top = 8
	box.content_margin_bottom = 8
	return box

## 创建原生弹窗中使用的清晰线性图标。
func _icon(paths: String, color: String = "61738f", size: int = 20) -> ImageTexture:
	var image := Image.new()
	image.load_svg_from_string('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 24 24"><g fill="none" stroke="#%s" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">%s</g></svg>' % [size, size, color, paths])
	return ImageTexture.create_from_image(image)

## 创建原生控件主题，不承担数据或绘图业务。
func create_theme() -> Theme:
	var theme := Theme.new()
	theme.default_font_size = 14
	var font := SystemFont.new()
	font.font_names = PackedStringArray(["Microsoft YaHei", "Noto Sans CJK SC", "sans-serif"])
	theme.default_font = font
	for type in ["Label", "Button", "LineEdit", "TextEdit", "OptionButton", "CheckBox", "Tree", "ItemList", "PopupMenu", "SpinBox"]:
		theme.set_color("font_color", type, Color("202938"))
		theme.set_color("font_hover_color", type, Color("315ee7"))
		theme.set_color("font_pressed_color", type, Color("315ee7"))
		theme.set_color("font_hover_pressed_color", type, Color("315ee7"))
		theme.set_color("font_focus_color", type, Color("315ee7"))
		theme.set_color("font_disabled_color", type, Color("a1a9b8"))
		theme.set_color("font_readonly_color", type, Color("576278"))
		theme.set_color("font_uneditable_color", type, Color("576278"))
	for type in ["LineEdit", "TextEdit"]:
		theme.set_stylebox("read_only", type, _box(Color("f9fafc"), Color("e7ebf1")))
	theme.set_stylebox("normal", "TextEdit", _box(Color.WHITE, Color("e7ebf1")))
	for type in ["Button", "OptionButton", "LineEdit", "SpinBox"]:
		theme.set_stylebox("normal", type, _box(Color.WHITE, Color("e7ebf1")))
		theme.set_stylebox("hover", type, _box(Color("f2f5fb"), Color("cad6ec")))
		theme.set_stylebox("pressed", type, _box(Color("edf1ff"), Color("b4c5ff")))
		theme.set_stylebox("disabled", type, _box(Color("f5f7fa"), Color("e7ebf1")))
		var focus := _box(Color(0, 0, 0, 0), Color("90a9ff"))
		focus.set_border_width_all(2)
		theme.set_stylebox("focus", type, focus)
	theme.set_stylebox("panel", "PanelContainer", _box(Color.WHITE, Color("e7ebf1"), 10))
	theme.set_stylebox("panel", "PopupMenu", _box(Color.WHITE, Color("dce2ed")))
	theme.set_stylebox("hover", "PopupMenu", _box(Color("edf1ff"), Color("d7e1ff")))
	theme.set_color("font_accelerator_color", "PopupMenu", Color("61738f"))
	# 窗口装饰使用 embedded_border；覆盖实际的原生标题栏而不是未使用的 panel。
	var window_border := _box(Color("f3f7ff"), Color("ccd9ee"), 12)
	window_border.expand_margin_left = 8
	window_border.expand_margin_right = 8
	window_border.expand_margin_top = 44
	window_border.expand_margin_bottom = 8
	window_border.content_margin_top = 36
	window_border.shadow_color = Color(0.12, 0.20, 0.34, 0.18)
	window_border.shadow_size = 14
	window_border.shadow_offset = Vector2(0, 6)
	theme.set_stylebox("embedded_border", "Window", window_border)
	theme.set_stylebox("embedded_unfocused_border", "Window", window_border.duplicate())
	theme.set_color("title_color", "Window", Color("263b5b"))
	theme.set_color("title_outline_modulate", "Window", Color.TRANSPARENT)
	theme.set_font("title_font", "Window", font)
	theme.set_font_size("title_font_size", "Window", 17)
	theme.set_constant("title_height", "Window", 38)
	theme.set_constant("close_h_offset", "Window", 24)
	theme.set_constant("close_v_offset", "Window", 24)
	theme.set_icon("close", "Window", _icon('<path d="m6 6 12 12M6 18 18 6"/>'))
	theme.set_icon("close_pressed", "Window", _icon('<path d="m6 6 12 12M6 18 18 6"/>', "315ee7"))
	var dialog_panel := _box(Color.WHITE, Color("e0e8f4"), 10)
	dialog_panel.content_margin_left = 24
	dialog_panel.content_margin_right = 24
	dialog_panel.content_margin_top = 20
	dialog_panel.content_margin_bottom = 20
	theme.set_stylebox("panel", "AcceptDialog", dialog_panel)
	theme.set_constant("buttons_separation", "AcceptDialog", 12)
	theme.set_stylebox("panel", "PopupPanel", _box(Color.WHITE, Color("d6e1f2"), 10))
	# 颜色面板、文件面板与确认窗口沿用相同的浅色交互控件。
	theme.set_constant("margin", "ColorPicker", 12)
	theme.set_constant("sv_width", "ColorPicker", 300)
	theme.set_constant("sv_height", "ColorPicker", 230)
	theme.set_constant("label_width", "ColorPicker", 42)
	theme.set_color("folder_icon_color", "FileDialog", Color("6287d8"))
	theme.set_color("file_icon_color", "FileDialog", Color("7b8da7"))
	for kind in ["TabContainer", "TabBar"]:
		theme.set_stylebox("tab_selected", kind, _box(Color("e9efff"), Color("bfd0f9")))
		theme.set_stylebox("tab_unselected", kind, _box(Color("f6f8fc"), Color("e2e8f2")))
		theme.set_stylebox("tab_hovered", kind, _box(Color("f0f4fd"), Color("cbd9f0")))
		theme.set_stylebox("tab_disabled", kind, _box(Color("f6f8fc"), Color("e7ebf1")))
		theme.set_color("font_selected_color", kind, Color("315ee7"))
		theme.set_color("font_unselected_color", kind, Color("61738f"))
		theme.set_color("font_hovered_color", kind, Color("315ee7"))
	theme.set_stylebox("panel", "TabContainer", _box(Color.WHITE, Color("e2e8f2")))
	theme.set_stylebox("tabbar_background", "TabContainer", _box(Color.WHITE, Color.TRANSPARENT))
	for kind in ["HSlider", "VSlider"]:
		var track := _box(Color("e5ebf5"), Color("d9e2f0"), 3)
		track.content_margin_top = 3
		track.content_margin_bottom = 3
		theme.set_stylebox("slider", kind, track)
		theme.set_stylebox("grabber_area", kind, _box(Color("91adf7"), Color("91adf7"), 3))
		theme.set_stylebox("grabber_area_highlight", kind, _box(Color("638bec"), Color("638bec"), 3))
	var check := _icon('<path d="M3 3h18v18H3zM7 12l4 4 6-8"/>', "315ee7")
	for kind in ["CheckBox", "CheckButton"]:
		theme.set_icon("checked", kind, check)
		theme.set_icon("unchecked", kind, _icon('<rect x="3" y="3" width="18" height="18" rx="4"/>', "b4c2d8"))
	theme.set_icon("screen_picker", "ColorPicker", _icon('<path d="m15 3 6 6-4 4-6-6zM12 8l4 4-9 9H3v-4z"/>', "315ee7"))
	theme.set_icon("add_preset", "ColorPicker", _icon('<path d="M12 4v16M4 12h16"/>', "315ee7"))
	theme.set_icon("menu_option", "ColorPicker", _icon('<path d="M4 6h16M4 12h16M4 18h16"/>'))
	theme.set_icon("sample_revert", "ColorPicker", _icon('<path d="m8 4-5 5 5 5M3 9h11a7 7 0 0 1 0 14"/>'))
	for kind in ["ColorPickerButton"]:
		for state in ["normal", "hover", "pressed", "disabled", "focus"]:
			theme.set_stylebox(state, kind, theme.get_stylebox(state, "Button").duplicate())
	theme.set_stylebox("panel", "ItemList", _box(Color("f9fafc"), Color("e7ebf1")))
	theme.set_stylebox("selected", "ItemList", _box(Color("edf1ff"), Color("d7e1ff")))
	theme.set_stylebox("selected_focus", "ItemList", _box(Color("edf1ff"), Color("b4c5ff")))
	theme.set_color("font_selected_color", "ItemList", Color("315ee7"))
	theme.set_stylebox("panel", "Tree", _box(Color("f9fafc"), Color("e7ebf1")))
	theme.set_stylebox("selected", "Tree", _box(Color("edf1ff"), Color("d7e1ff")))
	theme.set_stylebox("selected_focus", "Tree", _box(Color("edf1ff"), Color("b4c5ff")))
	theme.set_color("font_selected_color", "Tree", Color("315ee7"))
	# 列表在悬停且选中时使用独立主题项，必须同步覆盖默认白色文字。
	for kind in ["Tree", "ItemList"]:
		for state in ["font_hovered_color", "font_hovered_selected_color"]:
			theme.set_color(state, kind, Color("315ee7"))
		theme.set_stylebox("hovered", kind, _box(Color("f0f4fc"), Color("e0e7f3")))
		theme.set_stylebox("hovered_selected", kind, _box(Color("e5edff"), Color("bfd0f9")))
		theme.set_stylebox("hovered_selected_focus", kind, _box(Color("e5edff"), Color("a9bff5")))
	theme.set_color("font_hovered_dimmed_color", "Tree", Color("61738f"))
	theme.set_stylebox("hovered_dimmed", "Tree", _box(Color("f4f6fb"), Color("e4eaf3")))
	theme.set_type_variation("DialogPrimaryButton", "Button")
	for state in ["normal", "hover", "pressed"]:
		var primary_color := Color("315ee7") if state == "normal" else Color("426eef") if state == "hover" else Color("244cc8")
		theme.set_stylebox(state, "DialogPrimaryButton", _box(primary_color, primary_color, 8))
	for state in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color"]:
		theme.set_color(state, "DialogPrimaryButton", Color.WHITE)
	theme.set_color("selection_color", "LineEdit", Color("dfe8ff"))
	theme.set_color("font_selected_color", "LineEdit", Color("315ee7"))
	theme.set_color("caret_color", "LineEdit", Color("315ee7"))
	theme.set_color("font_placeholder_color", "LineEdit", Color("98a2b3"))
	theme.set_constant("separation", "VBoxContainer", 8)
	theme.set_constant("separation", "HBoxContainer", 8)
	theme.set_constant("h_separation", "GridContainer", 8)
	theme.set_constant("v_separation", "GridContainer", 8)
	return theme

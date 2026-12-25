extends RefCounted
## 两套桌面工作台主题共用的原生控件样式工厂。

## 构造带完整内边距的圆角背景。
func _box(fill: Color, border: Color, radius: int = 3) -> StyleBoxFlat:
	var box := StyleBoxFlat.new()
	box.bg_color = fill
	box.border_color = border
	box.set_border_width_all(1)
	box.set_corner_radius_all(radius)
	box.content_margin_left = 5
	box.content_margin_right = 5
	box.content_margin_top = 3
	box.content_margin_bottom = 3
	return box

## 生成颜色随主题变化的细线图标。
func _icon(paths: String, color: Color, size: int = 20) -> ImageTexture:
	var image := Image.new()
	image.load_svg_from_string('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 24 24"><g fill="none" stroke="#%s" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round">%s</g></svg>' % [size, size, color.to_html(false), paths])
	return ImageTexture.create_from_image(image)

## 从稳定主题标识创建完整主题；未知标识回退至香槟金。
func create_theme(id: String = "champagne") -> Theme:
	var dark := id == "midnight"
	var values := {
		"background": "0B0E17" if dark else "F7F1E6",
		"sidebar": "0D1527" if dark else "FFF9EB",
		"bar": "0E1729" if dark else "FFFAF0",
		"card": "121C30" if dark else "FFFDF7",
		"input": "0C1425" if dark else "FFFDF8",
		"button": "17233A" if dark else "F7EDD9",
		"hover": "22314E" if dark else "F1DFB6",
		"border": "283550" if dark else "DED0B3",
		"text": "EAF0FF" if dark else "352817",
		"muted": "9AAAC7" if dark else "6D5B45",
		"primary": "4A50D4" if dark else "DCAD52",
		"primary_hover": "646AF2" if dark else "EBBE66",
		"primary_text": "FFFFFF" if dark else "342207",
		"accent": "6DE8F4" if dark else "795015",
		"secondary": "A597FF" if dark else "795015",
		"selected": "252650" if dark else "F5E2B4",
		"selected_border": "646AF2" if dark else "AE7C27",
		"success": "57E8A9" if dark else "28633F",
		"error": "FF8DA7" if dark else "AA3450"
	}
	var theme := Theme.new()
	var c := {}
	for key in values:
		c[key] = Color(values[key])
		theme.set_color(key, "Workbench", c[key])
	var font := SystemFont.new()
	font.font_names = PackedStringArray(["Microsoft YaHei", "Noto Sans CJK SC", "sans-serif"])
	theme.default_font = font
	theme.default_font_size = 14
	var focus := _box(Color.TRANSPARENT, c.accent)
	focus.set_border_width_all(2)
	for kind in ["Label", "RichTextLabel", "Button", "OptionButton", "MenuButton", "CheckBox", "CheckButton", "LineEdit", "TextEdit", "CodeEdit", "SpinBox", "Tree", "ItemList", "PopupMenu", "TabBar", "TabContainer", "GraphNode"]:
		for key in ["font_color", "default_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color", "title_color"]:
			theme.set_color(key, kind, c.text)
		for key in ["font_hover_color", "font_hovered_color", "font_selected_color", "font_hovered_selected_color"]:
			theme.set_color(key, kind, c.accent)
		for key in ["font_disabled_color", "font_readonly_color", "font_uneditable_color", "font_placeholder_color", "font_accelerator_color", "font_hovered_dimmed_color"]:
			theme.set_color(key, kind, c.muted)
		theme.set_color("font_outline_color", kind, Color.TRANSPARENT)
		theme.set_color("icon_normal_color", kind, c.muted)
		for key in ["icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color", "icon_focus_color"]:
			theme.set_color(key, kind, c.accent)
		theme.set_color("icon_disabled_color", kind, Color(c.muted, 0.45))
	for kind in ["Button", "OptionButton", "MenuButton", "ColorPickerButton", "CheckBox", "CheckButton"]:
		for state in ["normal", "hover", "pressed", "hover_pressed", "disabled"]:
			var fill: Color = c.button if state == "normal" else c.hover if state == "hover" else c.card if state == "disabled" else c.selected
			theme.set_stylebox(state, kind, _box(fill, c.selected_border if state.contains("pressed") else c.border))
		theme.set_stylebox("focus", kind, focus)
	for variation in ["DialogPrimaryButton", "PrimaryButton", "NavigationButton", "CompactNavigationButton", "IconButton", "BadgeLabel", "SidebarPanel", "CompactSidebarPanel", "BarPanel", "CompactPanel"]:
		theme.set_type_variation(variation, "Button" if variation.ends_with("Button") else "Label" if variation == "BadgeLabel" else "PanelContainer")
	for kind in ["DialogPrimaryButton", "PrimaryButton"]:
		for state in ["normal", "hover", "pressed", "hover_pressed"]:
			theme.set_stylebox(state, kind, _box(c.primary if state == "normal" else c.primary_hover if state == "hover" else c.selected_border, c.primary))
		for state in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color", "icon_normal_color", "icon_hover_color", "icon_pressed_color"]:
			theme.set_color(state, kind, c.primary_text)
	for state in ["normal", "hover", "pressed", "hover_pressed", "disabled", "focus"]:
		var icon_box: StyleBoxFlat = theme.get_stylebox(state, "Button").duplicate()
		icon_box.content_margin_left = 3
		icon_box.content_margin_right = 3
		icon_box.content_margin_top = 3
		icon_box.content_margin_bottom = 3
		theme.set_stylebox(state, "IconButton", icon_box)
		var nav_box: StyleBoxFlat = theme.get_stylebox(state, "Button").duplicate()
		nav_box.content_margin_top = 10
		nav_box.content_margin_bottom = 10
		nav_box.content_margin_right = 44
		if state == "normal": nav_box.bg_color = Color.TRANSPARENT; nav_box.border_color = Color.TRANSPARENT
		if state.contains("pressed"): nav_box.border_width_left = 3; nav_box.border_color = c.selected_border
		theme.set_stylebox(state, "NavigationButton", nav_box)
		var compact_nav: StyleBoxFlat = nav_box.duplicate()
		compact_nav.content_margin_left = 5; compact_nav.content_margin_right = 5
		compact_nav.content_margin_top = 4; compact_nav.content_margin_bottom = 4
		theme.set_stylebox(state, "CompactNavigationButton", compact_nav)
	var badge := _box(c.selected, c.border, 7)
	badge.content_margin_left = 6; badge.content_margin_right = 6; badge.content_margin_top = 3; badge.content_margin_bottom = 3
	theme.set_stylebox("normal", "BadgeLabel", badge)
	theme.set_font_size("font_size", "BadgeLabel", 11)
	for kind in ["CheckBox", "CheckButton"]:
		for state in ["normal", "pressed", "hover_pressed", "disabled"]:
			theme.set_stylebox(state, kind, _box(Color.TRANSPARENT, Color.TRANSPARENT))
	theme.set_type_variation("ErrorLineEdit", "LineEdit")
	theme.set_stylebox("normal", "ErrorLineEdit", _box(c.input, c.error))
	theme.set_stylebox("focus", "ErrorLineEdit", _box(Color.TRANSPARENT, c.error))
	theme.set_type_variation("ErrorLabel", "Label")
	theme.set_color("font_color", "ErrorLabel", c.error)
	theme.set_color("font_color", "BadgeLabel", c.secondary)
	for kind in ["LineEdit", "TextEdit", "CodeEdit"]:
		for state in ["normal", "read_only"]: theme.set_stylebox(state, kind, _box(c.input, c.border))
		theme.set_stylebox("focus", kind, focus)
		theme.set_color("caret_color", kind, c.accent)
		theme.set_color("selection_color", kind, c.selected)
		theme.set_color("font_selected_color", kind, c.text)
		theme.set_color("background_color", kind, c.input)
		theme.set_color("current_line_color", kind, c.selected)
	for kind in ["PanelContainer", "Panel", "PopupMenu", "PopupPanel", "AcceptDialog", "TabContainer", "Tree", "ItemList"]:
		theme.set_stylebox("panel", kind, _box(c.card, c.border, 3))
	for role in ["SidebarPanel", "CompactSidebarPanel", "BarPanel", "CompactPanel"]:
		var box := _box(c.sidebar if role in ["SidebarPanel", "CompactSidebarPanel"] else c.bar if role == "BarPanel" else c.card, c.border, 0 if role != "CompactPanel" else 8)
		if role == "CompactPanel": box.content_margin_left = 4; box.content_margin_right = 4; box.content_margin_top = 4; box.content_margin_bottom = 4
		if role == "CompactSidebarPanel": box.content_margin_left = 3; box.content_margin_right = 3; box.content_margin_top = 5; box.content_margin_bottom = 5
		theme.set_stylebox("panel", role, box)
	for kind in ["Tree", "ItemList", "PopupMenu"]:
		for state in ["selected", "selected_focus", "hovered_selected", "hovered_selected_focus", "hover", "hovered", "hovered_dimmed"]:
			theme.set_stylebox(state, kind, _box(c.selected if state.contains("selected") else c.hover, c.selected_border if state.contains("focus") else c.border))
		theme.set_stylebox("focus", kind, focus)
	for kind in ["TabContainer", "TabBar"]:
		for state in ["selected", "unselected", "hovered", "disabled", "focus"]:
			theme.set_stylebox("tab_" + state, kind, focus if state == "focus" else _box(c.selected if state == "selected" else c.hover if state == "hovered" else c.bar, c.selected_border if state == "selected" else c.border))
		theme.set_color("font_selected_color", kind, c.accent)
		theme.set_color("font_unselected_color", kind, c.muted)
		theme.set_color("font_hovered_color", kind, c.text)
	theme.set_stylebox("tabbar_background", "TabContainer", _box(c.bar, c.border))
	var window := _box(c.bar, c.border, 12)
	window.expand_margin_left = 8
	window.expand_margin_right = 8
	window.expand_margin_top = 44
	window.expand_margin_bottom = 8
	window.content_margin_top = 36
	window.shadow_color = Color(0.0, 0.0, 0.04, 0.4) if dark else Color(0.25, 0.16, 0.05, 0.16)
	window.shadow_size = 14
	window.shadow_offset = Vector2(0, 6)
	for state in ["embedded_border", "embedded_unfocused_border"]: theme.set_stylebox(state, "Window", window)
	theme.set_color("title_color", "Window", c.text)
	theme.set_color("title_outline_modulate", "Window", Color.TRANSPARENT)
	theme.set_font("title_font", "Window", font)
	theme.set_font_size("title_font_size", "Window", 17)
	theme.set_constant("title_height", "Window", 38)
	theme.set_constant("close_h_offset", "Window", 24)
	theme.set_constant("close_v_offset", "Window", 24)
	for state in ["close", "close_pressed"]: theme.set_icon(state, "Window", _icon('<path d="m6 6 12 12M6 18 18 6"/>', c.muted if state == "close" else c.accent))
	theme.set_constant("buttons_separation", "AcceptDialog", 12)
	theme.set_stylebox("panel", "TooltipPanel", _box(c.bar, c.selected_border))
	theme.set_color("font_color", "TooltipLabel", c.text)
	for kind in ["HSeparator", "VSeparator"]:
		var line := _box(c.border, c.border, 0)
		line.content_margin_top = 1; line.content_margin_bottom = 0; line.content_margin_left = 1; line.content_margin_right = 0
		theme.set_stylebox("separator", kind, line)
	for kind in ["HScrollBar", "VScrollBar", "HSlider", "VSlider"]:
		var track := _box(c.input, c.border, 3)
		track.content_margin_top = 3; track.content_margin_bottom = 3; track.content_margin_left = 3; track.content_margin_right = 3
		for state in ["scroll", "scroll_focus", "slider"]: theme.set_stylebox(state, kind, track)
		for state in ["grabber", "grabber_highlight", "grabber_pressed", "grabber_area", "grabber_area_highlight"]: theme.set_stylebox(state, kind, _box(c.border if state == "grabber" else c.primary, c.border, 3))
	for kind in ["CheckBox", "CheckButton"]:
		for state in ["checked", "checked_disabled", "unchecked", "unchecked_disabled"]:
			theme.set_icon(state, kind, _icon('<rect x="3" y="3" width="18" height="18" rx="4"/>' + ('<path d="m7 12 4 4 6-8"/>' if state.begins_with("checked") else ''), c.muted if state.ends_with("disabled") else c.accent))
	for kind in ["OptionButton", "MenuButton"]: theme.set_icon("arrow", kind, _icon('<path d="m6 9 6 6 6-6"/>', c.muted, 16))
	for state in ["arrow", "arrow_collapsed"]: theme.set_icon(state, "Tree", _icon('<path d="m6 9 6 6 6-6"/>' if state == "arrow" else '<path d="m9 6 6 6-6 6"/>', c.muted, 16))
	theme.set_constant("draw_guides", "Tree", 0)
	theme.set_color("guide_color", "Tree", c.border)
	theme.set_color("relationship_line_color", "Tree", c.border)
	theme.set_color("folder_icon_color", "FileDialog", c.accent)
	theme.set_color("file_icon_color", "FileDialog", c.muted)
	theme.set_constant("margin", "ColorPicker", 12)
	theme.set_constant("sv_width", "ColorPicker", 300)
	theme.set_constant("sv_height", "ColorPicker", 230)
	theme.set_constant("label_width", "ColorPicker", 42)
	for key in ["separation"]:
		for kind in ["VBoxContainer", "HBoxContainer"]: theme.set_constant(key, kind, 3)
	for key in ["h_separation", "v_separation"]: theme.set_constant(key, "GridContainer", 4)
	theme.set_constant("v_separation", "Tree", 1)
	theme.set_constant("h_separation", "Tree", 3)
	for kind in ["HFlowContainer", "VFlowContainer"]:
		for key in ["h_separation", "v_separation"]: theme.set_constant(key, kind, 2)
	# 文件标签的关闭按钮与图标在亮暗主题下均保持清晰。
	theme.set_icon("close", "TabBar", _icon('<path d="m6 6 12 12M6 18 18 6"/>', c.muted, 14))
	theme.set_color("icon_unselected_color", "TabBar", c.muted)
	theme.set_color("icon_selected_color", "TabBar", c.accent)
	return theme

import React from "react";
import { useValue } from "cs2/api";
import { Button, Tooltip } from "cs2/ui";
import {
    adjustBrushSize,
    BRUSH_SELECTION_MODE,
    brushDrawing$,
    brushShape$,
    brushSize$,
    importantModalOpen$,
    roadFacilitiesBusy$,
    setBrushShape,
    setColorModalOpen,
    setGameStyle,
    setWhiteGlass,
    whiteGlass$,
    setSelectionMode,
    switchFromBulldoze,
    undoBusy$,
} from "./bindings";
import {
    COLOR_PALETTE_ICON,
    INFO_ICON,
    MARQUEE_ICON,
    ModeToolButton,
    renderRichTooltip,
} from "./marquee-shared";
import { vanillaRefs } from "./vanilla-refs";
import styles from "./bulldoze-marquee-section.module.scss";

import rectMark from "./mark-rect.svg";
import polygonMark from "./mark-polygon.svg";
import strokeMark from "./mark-stroke.svg";
import brushMark from "./mark-brush.svg";

const modeIcons = [rectMark, polygonMark, strokeMark, brushMark];

export type PanelTabId = "targets" | "presets" | "options";

export interface MarqueeHeaderProps {
    active: boolean;
    selectionMode: number;
    colorModalOpen: boolean;
    modeInfoOpen: boolean;
    gameStyle: boolean;
    activeTab: PanelTabId;
    onToggleModeInfo: () => void;
    onChangeTab: (tab: PanelTabId) => void;
    t: (id: string, fallback: string) => string;
}

const brushShapes = [
    { value: 0, id: "BulkDelete.BrushCircle", label: "Circle" },
    { value: 1, id: "BulkDelete.BrushSquare", label: "Square" },
    { value: 2, id: "BulkDelete.BrushStar", label: "Star" },
];

const interfaceStyles = [
    { value: "white", id: "BulkDelete.InterfaceStyleWhite", label: "Frost" },
    { value: "prism", id: "BulkDelete.InterfaceStyleClassic", label: "Prism" },
    { value: "game", id: "BulkDelete.InterfaceStyleGame", label: "Game style" },
];

function BrushControls({ t, colorModalOpen }: Pick<MarqueeHeaderProps, "t" | "colorModalOpen">): JSX.Element {
    const shape = useValue(brushShape$);
    const size = useValue(brushSize$);
    const drawing = useValue(brushDrawing$);
    const undoBusy = useValue(undoBusy$);
    const importantModalOpen = useValue(importantModalOpen$);
    const facilitiesBusy = useValue(roadFacilitiesBusy$);
    const disabled = drawing || undoBusy || importantModalOpen || facilitiesBusy || colorModalOpen;
    const smaller = t("BulkDelete.BrushSmaller", "Decrease brush size");
    const larger = t("BulkDelete.BrushLarger", "Increase brush size");
    const focusKey = vanillaRefs.FOCUS_DISABLED;

    return (
        <div className={styles.brushControlsRow}>
            <div className={styles.modeSwitcherGroup} role="group" aria-label={t("BulkDelete.BrushShape", "Brush shape")}>
                {brushShapes.map((item) => (
                    <Button
                        key={item.value}
                        variant="flat"
                        focusKey={focusKey}
                        selected={shape === item.value}
                        disabled={disabled}
                        className={`${styles.modeSwitcherBtn} ${shape === item.value ? styles.modeSwitcherBtnActive : ""}`}
                        onSelect={() => setBrushShape(item.value)}
                    >
                        {t(item.id, item.label)}
                    </Button>
                ))}
            </div>
            <div className={styles.modeSwitcherGroup} role="group" aria-label={t("BulkDelete.BrushSize", "Brush size")}>
                <Tooltip tooltip={smaller}>
                    <Button variant="flat" focusKey={focusKey} disabled={disabled || size <= 8}
                        className={`${styles.modeSwitcherBtn} ${styles.brushSizeButton}`} aria-label={smaller}
                        onSelect={() => adjustBrushSize(-1)}>
                        −
                    </Button>
                </Tooltip>
                <span className={styles.brushSizeValue}>{size} {t("BulkDelete.UnitMeters", "m")}</span>
                <Tooltip tooltip={larger}>
                    <Button variant="flat" focusKey={focusKey} disabled={disabled || size >= 128}
                        className={`${styles.modeSwitcherBtn} ${styles.brushSizeButton}`} aria-label={larger}
                        onSelect={() => adjustBrushSize(1)}>
                        +
                    </Button>
                </Tooltip>
            </div>
        </div>
    );
}

export function MarqueeHeader(props: MarqueeHeaderProps): JSX.Element {
    const {
        active,
        selectionMode,
        colorModalOpen,
        modeInfoOpen,
        gameStyle,
        activeTab,
        onToggleModeInfo,
        onChangeTab,
        t,
    } = props;

    const focusDisabledKey = vanillaRefs.FOCUS_DISABLED;

    const whiteGlass = useValue(whiteGlass$);
    const theme = gameStyle ? "game" : whiteGlass ? "white" : "prism";
    const selectionModes: { mode: number; labelId: string; fallback: string; descId: string; descFallback: string }[] = [
        {
            mode: 0,
            labelId: "BulkDelete.SelectionModeRect",
            fallback: "Rect",
            descId: "BulkDelete.DescSelectionModeRect",
            descFallback: "Rectangle selection: drag to box-select, or click once to quick-pick a cell.",
        },
        {
            mode: 1,
            labelId: "BulkDelete.SelectionModePolygon",
            fallback: "Polygon",
            descId: "BulkDelete.DescSelectionModePolygon",
            descFallback: "Polygon selection: click to add vertices, click start or press Enter to close (max 64).",
        },
        {
            mode: 2,
            labelId: "BulkDelete.SelectionModeFreehand",
            fallback: "Stroke",
            descId: "BulkDelete.DescSelectionModeFreehand",
            descFallback: "Freehand stroke selection: hold left mouse button to draw, release to auto-close.",
        },
        {
            mode: BRUSH_SELECTION_MODE,
            labelId: "BulkDelete.SelectionModeBrush",
            fallback: "Brush",
            descId: "BulkDelete.DescSelectionModeBrush",
            descFallback: "Hold the left mouse button to paint and preview targets. Release to lock the stroke, and paint again to add to it.",
        },
    ];

    return (
        <div className={styles.panelHeader}>
            <div className={styles.headerTopRow}>
                <div className={styles.headerLeftGroup}>
                    <ModeToolButton
                        selected={active}
                        src={MARQUEE_ICON}
                        tooltipTitle={t("BulkDelete.Title", "Bulk Delete")}
                        tooltipDesc={t(
                            "BulkDelete.DescModeToggle",
                            "Toggle between Marquee drag-box deletion and standard single-click Bulldozer (Hotkey: Ctrl+Shift+X)."
                        )}
                        onSelect={switchFromBulldoze}
                    />
                    <div className={styles.modeSwitcherGroup}>
                        {selectionModes.map((item) => {
                            const isSelected = selectionMode === item.mode;
                            return (
                                <Tooltip
                                    key={item.mode}
                                    tooltip={renderRichTooltip(
                                        t(item.labelId, item.fallback),
                                        t(item.descId, item.descFallback)
                                    )}
                                >
                                    <Button
                                        variant="flat"
                                        focusKey={focusDisabledKey}
                                        selected={isSelected}
                                        className={
                                            isSelected
                                                ? `${styles.modeSwitcherBtn} ${styles.modeSwitcherBtnActive}`
                                                : styles.modeSwitcherBtn
                                        }
                                        onSelect={() => setSelectionMode(item.mode)}
                                    >
                                        {theme === "prism" && <span className={styles.modeRay} aria-hidden="true" />}
                                        {theme === "prism" && <img src={modeIcons[item.mode]} className={styles.modeIcon} alt="" />}
                                        {t(item.labelId, item.fallback)}
                                    </Button>
                                </Tooltip>
                            );
                        })}
                    </div>
                </div>

                <div className={styles.headerRightGroup}>
                    <ModeToolButton
                        selected={colorModalOpen}
                        src={COLOR_PALETTE_ICON}
                        tooltipTitle={t("BulkDelete.ColorBtn", "Colors")}
                        tooltipDesc={t("BulkDelete.ColorTooltip", "Customize Marquee & Highlight Colors")}
                        onSelect={() => setColorModalOpen(!colorModalOpen)}
                    />

                    <Button
                        variant="flat"
                        focusKey={focusDisabledKey}
                        className={
                            modeInfoOpen
                                ? `${styles.modeInfoToggleBtn} ${styles.modeInfoToggleBtnActive}`
                                : styles.modeInfoToggleBtn
                        }
                        onSelect={onToggleModeInfo}
                    >
                        <img src={INFO_ICON} className={styles.inlineBtnIcon} alt="" />
                        <span>{t("BulkDelete.ModeInfoBtn", "Details")}</span>
                    </Button>
                </div>
            </div>

            {selectionMode === BRUSH_SELECTION_MODE && <BrushControls t={t} colorModalOpen={colorModalOpen} />}

            <div className={styles.headerNavRow}>
                <div className={styles.navTabRow}>
                    <Button
                        variant="flat"
                        focusKey={focusDisabledKey}
                        className={`${styles.navTabBtn} ${activeTab === "targets" ? styles.navTabBtnActive : ""}`}
                        onSelect={() => onChangeTab("targets")}
                    >
                        {t("BulkDelete.TabTargets", "Targets")}
                    </Button>
                    <Button
                        variant="flat"
                        focusKey={focusDisabledKey}
                        className={`${styles.navTabBtn} ${activeTab === "presets" ? styles.navTabBtnActive : ""}`}
                        onSelect={() => onChangeTab("presets")}
                    >
                        {t("BulkDelete.PresetLabel", "Presets")}
                    </Button>
                    <Button
                        variant="flat"
                        focusKey={focusDisabledKey}
                        className={`${styles.navTabBtn} ${activeTab === "options" ? styles.navTabBtnActive : ""}`}
                        onSelect={() => onChangeTab("options")}
                    >
                        {t("BulkDelete.TabOptions", "Options")}
                    </Button>
                </div>

                <div className={styles.interfaceStylePicker} role="group" aria-label={t("BulkDelete.InterfaceStyle", "Interface style")}>
                    {interfaceStyles.map((item) => {
                        const selected = theme === item.value;
                        return (
                            <Button
                                key={item.id}
                                variant="flat"
                                focusKey={focusDisabledKey}
                                selected={selected}
                                aria-pressed={selected}
                                className={`${styles.interfaceStyleBtn} ${selected ? styles.interfaceStyleBtnActive : ""}`}
                                onSelect={() => item.value === "white" ? setWhiteGlass() : setGameStyle(item.value === "game")}
                            >
                                {t(item.id, item.label)}
                            </Button>
                        );
                    })}
                </div>
            </div>
        </div>
    );
}

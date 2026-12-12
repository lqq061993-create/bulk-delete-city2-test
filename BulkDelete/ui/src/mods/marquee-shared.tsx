import React from "react";
import ReactDOM from "react-dom";
import { useValue } from "cs2/api";
import { Button, Tooltip } from "cs2/ui";
import {
    boxDepthCells$,
    boxDepthMeters$,
    boxWidthCells$,
    boxWidthMeters$,
    countBuildings$,
    shapeAreaSqMeters$,
    shapeMode$,
    shapePerimeterMeters$,
    shapeVertexCount$,
    useMarqueeDimensionsState,
} from "./bindings";
import clearFiltersIconUrl from "./clear-filters-icon.svg";
import chevronDownIconUrl from "./chevron-down.svg";
import chevronUpIconUrl from "./chevron-up.svg";
import colorPaletteIconUrl from "./color-palette-icon.svg";
import confirmIconUrl from "./confirm-icon.svg";
import glowIconUrl from "./glow-icon.svg";
import infoIconUrl from "./info-icon.svg";
import lockIconUrl from "./lock-icon.svg";
import marqueeIconUrl from "./marquee-delete-icon.svg";
import skipReviewIconUrl from "./skip-review-icon.svg";
import starAllIconUrl from "./star-all-icon.svg";
import { vanillaRefs } from "./vanilla-refs";
import styles from "./bulldoze-marquee-section.module.scss";

export const CAMERA_ICON = "Media/Game/Icons/Camera.svg";
export const CONFIRM_ICON = confirmIconUrl;
export const LOCK_ICON = lockIconUrl;
export const MARQUEE_ICON = marqueeIconUrl;
export const CLEAR_FILTERS_ICON = clearFiltersIconUrl;
export const COLOR_PALETTE_ICON = colorPaletteIconUrl;
export const GLOW_ICON = glowIconUrl;
export const INFO_ICON = infoIconUrl;
export const CHEVRON_DOWN_ICON = chevronDownIconUrl;
export const CHEVRON_UP_ICON = chevronUpIconUrl;
export const SKIP_REVIEW_ICON = skipReviewIconUrl;
export const RESET_ICON = "Media/Game/Icons/NewUI/Reset_Button.svg";
export const STAR_ALL_ICON = starAllIconUrl;
export const ICON_RESIDENTIAL = "Media/Game/Icons/ZoneResidential.svg";
export const ICON_COMMERCIAL = "Media/Game/Icons/ZoneCommercial.svg";
export const ICON_INDUSTRIAL = "Media/Game/Icons/ZoneIndustrial.svg";
export const ICON_OFFICE = "Media/Game/Icons/ZoneOffice.svg";
export const ICON_SERVICES = "Media/Game/Icons/Services.svg";
export const ICON_BUILDINGS = "Media/Game/Icons/Services.svg";
export const ICON_NETWORKS = "Media/Game/Icons/Roads.svg";
export const ICON_TREES = "Media/Game/Icons/Trees.svg";
export const ICON_PROPS = "Media/Game/Icons/Props.svg";
export const ICON_DECALS = "Media/Game/Icons/PropsDecals.svg";
export const ICON_AREAS = "Media/Game/Icons/SurfaceAreaTool.svg";
export const ICON_MOVING = "Media/Game/Icons/GenericVehicle.svg";

export interface ZoneFilterSpec {
    key: "residential" | "commercial" | "industrial" | "office" | "buildings";
    labelId: string;
    fallback: string;
    descId: string;
    descFallback: string;
    icon: string;
    colorBarClass: string;
    colorHex: string;
    enabled: boolean;
    countBinding: typeof countBuildings$;
}

export interface AssetFilterSpec {
    key: "networks" | "trees" | "props" | "decals" | "areas" | "moving";
    labelId: string;
    fallback: string;
    descId: string;
    descFallback: string;
    icon: string;
    enabled: boolean;
    countBinding: typeof countBuildings$;
}

export function renderRichTooltip(title: string, desc: string): JSX.Element {
    const theme = vanillaRefs.descriptionTooltipTheme;
    return (
        <div className={styles.tooltipContainer}>
            <div className={theme?.title ?? styles.tooltipTitle}>{title}</div>
            <div className={theme?.content ?? styles.tooltipDesc}>{desc}</div>
        </div>
    );
}

export function SectionWrapper(props: {
    title: string;
    headerAccessory?: React.ReactNode;
    children: React.ReactNode;
}): JSX.Element {
    const FocusDisabledComp = vanillaRefs.FocusDisabled;
    const inner = FocusDisabledComp ? (
        <FocusDisabledComp disabled={true}>{props.children}</FocusDisabledComp>
    ) : (
        props.children
    );

    return (
        <div className={styles.panelSection}>
            <div className={styles.sectionHeaderRow}>
                <div className={styles.sectionTitle}>{props.title}</div>
                {props.headerAccessory && (
                    <div className={styles.sectionHeaderAccessory}>{props.headerAccessory}</div>
                )}
            </div>
            <div className={styles.sectionControls}>{inner}</div>
        </div>
    );
}

export function ModeToolButton(props: {
    selected: boolean;
    disabled?: boolean;
    src: string;
    tooltipTitle: string;
    tooltipDesc: string;
    captionIcon?: string;
    zoneTint?: string;
    onSelect: (e?: any) => void;
    children?: React.ReactNode;
}): JSX.Element {
    const VanillaToolButton = vanillaRefs.ToolButton;
    const focusDisabledKey = vanillaRefs.FOCUS_DISABLED;
    const tooltipNode = renderRichTooltip(props.tooltipTitle, props.tooltipDesc);
    const btnClass = props.disabled
        ? styles.toolBtnDisabled
        : props.selected
        ? styles.toolBtnRelative
        : styles.toolBtnUnselected;
    const handleSelect = (e?: any) => {
        if (!props.disabled) {
            props.onSelect(e);
        }
    };

    if (props.captionIcon) {
        return (
            <Tooltip tooltip={tooltipNode} delayTime={0}>
                <Button variant="flat" disabled={props.disabled} selected={props.selected}
                    focusKey={focusDisabledKey} onSelect={handleSelect}
                    className={`${styles.filterTile} ${props.selected ? styles.filterTileOn : ""}`}>
                    {props.selected && props.zoneTint && (
                        <span className={styles.zoneTint} aria-hidden="true"
                            style={{ backgroundImage: `linear-gradient(154deg, ${props.zoneTint} 0%, rgba(29, 55, 135, 0) 79%)` }} />
                    )}
                    <span className={styles.tileReflection} aria-hidden="true"><span className={styles.lightRay} /></span>
                    <img src={props.captionIcon} className={styles.filterIcon} alt="" />
                    <span className={styles.filterName}>{props.tooltipTitle}</span>
                    {props.children}
                </Button>
            </Tooltip>
        );
    }

    if (VanillaToolButton) {
        return (
            <VanillaToolButton
                selected={props.selected}
                disabled={props.disabled}
                src={props.src}
                tooltip={tooltipNode}
                onSelect={handleSelect}
                className={btnClass}
                focusKey={focusDisabledKey}
            >
                {props.children}
            </VanillaToolButton>
        );
    }

    return (
        <Tooltip tooltip={tooltipNode} delayTime={0}>
            <Button
                variant="icon"
                src={props.src}
                selected={props.selected}
                disabled={props.disabled}
                focusKey={focusDisabledKey}
                className={btnClass}
                onSelect={handleSelect}
            >
                {props.children}
            </Button>
        </Tooltip>
    );
}

export function FilterCountBadge(props: { binding: typeof countBuildings$ }): JSX.Element | null {
    const count = useValue(props.binding);
    if (count <= 0) {
        return null;
    }
    return <div className={styles.countBadge}>{count > 999 ? "999+" : count}</div>;
}

export function MarqueeDimensionPill(props: {
    unitCells: string;
    unitSqM: string;
    unitVertices: string;
}): JSX.Element | null {
    const shapeMode = useValue(shapeMode$);
    const shapeAreaSqMeters = useValue(shapeAreaSqMeters$);
    const shapePerimeterMeters = useValue(shapePerimeterMeters$);
    const shapeVertexCount = useValue(shapeVertexCount$);
    const boxWidthCells = useValue(boxWidthCells$);
    const boxDepthCells = useValue(boxDepthCells$);
    const boxWidthMeters = useValue(boxWidthMeters$);
    const boxDepthMeters = useValue(boxDepthMeters$);

    if ((shapeMode === 1 || shapeMode === 2) && shapeAreaSqMeters > 0) {
        return (
            <span className={styles.dimensionPill}>
                {shapeAreaSqMeters} {props.unitSqM} · {shapePerimeterMeters}m · {shapeVertexCount} {props.unitVertices}
            </span>
        );
    }
    if (boxWidthCells > 0) {
        return (
            <span className={styles.dimensionPill}>
                {boxWidthCells}×{boxDepthCells} {props.unitCells} ({boxWidthMeters}×{boxDepthMeters}m)
            </span>
        );
    }
    return null;
}

export function BorderDimensionLabels(props: {
    underground: boolean;
    className?: string;
    t: (id: string, fallback: string) => string;
}): JSX.Element | null {
    const sel = useMarqueeDimensionsState();
    const { underground, t } = props;

    const unitCells = t("BulkDelete.UnitCells", "cells");
    const unitSqM = t("BulkDelete.UnitSqMeters", "m²");
    const unitVertices = t("BulkDelete.UnitVertices", "pts");
    const simplifiedBadge = t("BulkDelete.EdgeSimplifiedBadge", "Simplified");
    const tagClass = underground ? styles.edgeDimTagUnderground : styles.edgeDimTag;
    const metersClass = underground ? styles.edgeDimMetersUnderground : styles.edgeDimMeters;
    const overlayClass = props.className ? `${styles.edgeLabelsOverlay} ${props.className}` : styles.edgeLabelsOverlay;

    const isNonRectShape = sel.shapeMode === 1 || sel.shapeMode === 2;
    let overlayNode: JSX.Element;

    if (isNonRectShape) {
        const showShapeLabel =
            (sel.dragging || sel.pending || sel.freehandDrawing || sel.polygonVertexCount >= 3) &&
            sel.shapeAreaSqMeters > 0;
        if (!showShapeLabel) {
            return null;
        }
        overlayNode = (
            <div className={overlayClass}>
                <div
                    className={tagClass}
                    style={{
                        left: `${(sel.widthLabelX * 100).toFixed(2)}%`,
                        top: `${(sel.widthLabelY * 100).toFixed(2)}%`,
                    }}
                >
                    {sel.shapeAreaSqMeters} {unitSqM} · {sel.shapePerimeterMeters}m
                    <span className={metersClass}>
                        ({sel.shapeVertexCount} {unitVertices}
                        {sel.shapeSimplified ? ` · ${simplifiedBadge}` : ""})
                    </span>
                </div>
            </div>
        );
    } else {
        if ((!sel.dragging && !sel.pending) || sel.boxWidthCells <= 0 || sel.boxDepthCells <= 0) {
            return null;
        }
        overlayNode = (
            <div className={overlayClass}>
                <div
                    className={tagClass}
                    style={{
                        left: `${(sel.widthLabelX * 100).toFixed(2)}%`,
                        top: `${(sel.widthLabelY * 100).toFixed(2)}%`,
                    }}
                >
                    {sel.boxWidthCells} {unitCells}
                    <span className={metersClass}>({sel.boxWidthMeters}m)</span>
                </div>
                <div
                    className={tagClass}
                    style={{
                        left: `${(sel.depthLabelX * 100).toFixed(2)}%`,
                        top: `${(sel.depthLabelY * 100).toFixed(2)}%`,
                    }}
                >
                    {sel.boxDepthCells} {unitCells}
                    <span className={metersClass}>({sel.boxDepthMeters}m)</span>
                </div>
            </div>
        );
    }

    if (typeof document !== "undefined" && document.body) {
        return ReactDOM.createPortal(overlayNode, document.body);
    }
    return overlayNode;
}

export function roadFacilityLabel(mode: number, t: (id: string, fallback: string) => string): string {
    return mode === 1
        ? t("BulkDelete.RoadTrafficLights", "Traffic lights")
        : t("BulkDelete.RoadCrosswalks", "Crosswalks");
}

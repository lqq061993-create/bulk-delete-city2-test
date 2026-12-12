import React from "react";
import { Button, Tooltip } from "cs2/ui";
import {
    BRUSH_SELECTION_MODE,
    clearSelection,
    confirmDelete,
    confirmPartialUndoDelete,
    confirmSkipReviewDelete,
    continueInterruptedDeletion,
    discardInterruptedDeletion,
    restoreLastSelection,
    reviewInterruptedDeletion,
    setImpactReportOpen,
    switchFromBulldoze,
    togglePickSimilar,
    useMarqueeCardState,
} from "./bindings";
import {
    MarqueeDimensionPill,
    renderRichTooltip,
    roadFacilityLabel,
    SKIP_REVIEW_ICON,
    STAR_ALL_ICON,
} from "./marquee-shared";
import { vanillaRefs } from "./vanilla-refs";
import styles from "./bulldoze-marquee-section.module.scss";

function ImpactReportCard(props: {
    raw: string;
    t: (id: string, fallback: string) => string;
    onClose: () => void;
}): JSX.Element | null {
    const { raw, t, onClose } = props;
    if (!raw) {
        return null;
    }
    const lines = raw.split("\n").filter(Boolean);
    return (
        <div className={styles.impactReportCard}>
            <div className={styles.impactReportHeader}>
                <span>{t("BulkDelete.ImpactReportTitle", "Demolition Impact Breakdown")}</span>
                <Button
                    variant="flat"
                    focusKey={vanillaRefs.FOCUS_DISABLED}
                    className={styles.customSlotClearBtn}
                    onSelect={onClose}
                >
                    ×
                </Button>
            </div>
            <div className={styles.impactReportList}>
                {lines.map((line, idx) => {
                    const parts = line.split("|");
                    const name = parts[0] || "";
                    const count = parts[1] || "0";
                    const isMore = name === "MORE";
                    return (
                        <div key={idx} className={styles.impactReportItem}>
                            <span style={{ overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" }}>
                                {isMore ? t("BulkDelete.ImpactReportMore", "+{0} other prefabs").replace("{0}", count) : name}
                            </span>
                            <span className={styles.impactReportItemCount}>{count}</span>
                        </div>
                    );
                })}
            </div>
        </div>
    );
}

function renderSelectionNotice(
    notice: string,
    selectedCount: number,
    t: (id: string, fallback: string) => string
): JSX.Element | null {
    if (!notice) return null;
    if (notice === "facility_running") {
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.RoadFacilityRunning", "Applying junction changes. Press Esc to stop.")}</span></div>;
    }
    if (notice.startsWith("facility_result|")) {
        const [, reason, submitted, skipped, pending, recorded] = notice.split("|");
        const summary = t("BulkDelete.RoadFacilityResult", "Submitted {0}. Skipped {1} invalid targets. {2} unprocessed.")
            .replace("{0}", submitted).replace("{1}", skipped).replace("{2}", pending);
        const status = reason === "history"
            ? t("BulkDelete.FacilityHistoryLost", "Recording changed or failed. Remaining changes stopped. Review the selection again.")
            : reason === "blocked"
            ? t("BulkDelete.RoadFacilityBlocked", "Stopped by the compatibility check.")
            : reason === "cancelled" ? t("BulkDelete.RoadFacilityCancelled", "Stopped by the player.") : "";
        return <div className={styles.infoHintBanner}><span>{status ? `${status} ${summary}` : summary}
            {recorded === "1" && " " + t("BulkDelete.FacilitySaved", "Submitted changes recorded.")}</span></div>;
    }
    if (notice === "rectangle_too_small") {
        return <div className={styles.infoHintBanner}>{t("BulkDelete.RectangleTooSmall", "Drag a wider rectangle on the map.")}</div>;
    }
    if (notice === "changed") {
        return <div className={styles.importantWarnBanner}>{t("BulkDelete.SelectionChanged", "The affected objects changed. Review the selection before confirming again.")}</div>;
    }
    if (notice === "deletion_preparing") {
        return <div className={styles.infoHintBanner} role="status">{t("BulkDelete.DeletionPreparing", "Preparing demolition. Press Esc to cancel.")}</div>;
    }
    if (notice.startsWith("deleting|")) {
        const remaining = notice.split("|")[1];
        return <div className={styles.infoHintBanner}>{t("BulkDelete.DeletionProgress", "Deleting in batches. {0} targets left. Esc stops.").replace("{0}", remaining)}</div>;
    }
    if (notice === "resume_unavailable") {
        return <div className={styles.infoHintBanner}>{t("BulkDelete.ResumeUnavailable", "No recorded targets can be removed under the current filters and protections.")}</div>;
    }
    if (notice === "deletion_blocked_compat") {
        return <div className={styles.importantWarnBanner}>{t("BulkDelete.DeletionBlockedCompat", "This game build is not verified; demolition is unavailable.")}</div>;
    }
    if (notice === "undo_record_failed") {
        return <div className={styles.importantWarnBanner} role="alert">{t("BulkDelete.UndoRecordFailed", "Undo recording was interrupted. Submitted items may not be recoverable. Check history before continuing.")}</div>;
    }
    if (notice === "undo_busy") {
        return <div className={styles.infoHintBanner} role="status">{t("BulkDelete.UndoBusyNotice", "Finish or stop the current undo or redo before deleting.")}</div>;
    }
    if (notice === "deletion_observe_timeout") {
        return <div className={styles.importantWarnBanner}>{t("BulkDelete.DeletionObserveTimeout", "Timed out waiting for demolition results; further submissions are paused.")}</div>;
    }
    if (notice.startsWith("deletion_remainder_discarded|")) {
        const [, submitted] = notice.split("|");
        return (
            <div className={styles.infoHintBanner} role="status">
                {t(
                    "BulkDelete.DeletionRemainderDiscarded",
                    "Discarded the remaining targets. {0} objects were already submitted for deletion."
                ).replace("{0}", submitted)}
            </div>
        );
    }
    if (notice === "deletion_stopped" || notice === "deletion_changed") {
        return (
            <div className={styles.importantWarnBanner}>
                {notice === "deletion_changed"
                    ? t("BulkDelete.DeletionChanged", "The remaining targets changed. Review the area before continuing; already submitted deletions still apply.")
                    : t("BulkDelete.DeletionStopped", "Batch demolition stopped.")}
            </div>
        );
    }
    if (notice.startsWith("excluded|")) {
        const excludedCount = notice.split("|")[1] || "0";
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.SelectionExcludedImportant", "Excluded {0} important building(s). Review the remaining {1} object(s) and confirm to delete.").replace("{0}", excludedCount).replace("{1}", String(selectedCount))}</span></div>;
    }
    if (notice.startsWith("excluded_all|")) {
        const excludedCount = notice.split("|")[1] || "0";
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.SelectionExcludedAllImportant", "Excluded all {0} important building(s); no remaining objects in selection.").replace("{0}", excludedCount)}</span></div>;
    }
    if (notice.startsWith("hidden_retained|")) {
        const retainedCount = notice.split("|")[1] || "0";
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.SelectionHiddenRetained", "No matches under current filters, but {0} manually added object(s) are retained. Re-enable filters to restore, or use ESC / Clear to reset.").replace("{0}", retainedCount)}</span></div>;
    }
    if (notice === "hidden_box") {
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.SelectionHiddenBox", "No matches inside the locked marquee under current filters. Adjust filters to restore, or use ESC / Clear to reset.")}</span></div>;
    }
    if (notice.startsWith("similar_matched|")) {
        const matchedCount = notice.slice("similar_matched|".length);
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.PickSimilarMatched", "Kept {0} matching object(s) of the selected type.").replace("{0}", matchedCount)}</span></div>;
    }
    if (notice === "similar_no_target") {
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.PickSimilarNoTarget", "No valid object under cursor. Click an object in the city.")}</span></div>;
    }
    if (notice === "similar_no_prefab") {
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.PickSimilarNoPrefab", "Target object has no prefab metadata; cannot match same type.")}</span></div>;
    }
    if (notice === "similar_no_match") {
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.PickSimilarNoMatch", "No matching objects of that type found in the current selection; selection preserved.")}</span></div>;
    }
    if (notice === "similar_blocked_polygon") {
        return <div className={styles.infoHintBanner}><span>{t("BulkDelete.PickSimilarBlockedPolygon", "Match Same is unavailable while drawing a polygon — finish or cancel the polygon draft first.")}</span></div>;
    }
    return null;
}

export function MarqueeFooter(props: {
    active: boolean;
    underground: boolean;
    hasAnyFilter: boolean;
    hasUndergroundFilter: boolean;
    modalOpen: boolean;
    roadFacilityMode: number;
    t: (id: string, fallback: string) => string;
}): JSX.Element | null {
    const sel = useMarqueeCardState();
    const {
        active,
        t,
        underground,
        hasAnyFilter,
        hasUndergroundFilter,
        modalOpen,
        roadFacilityMode,
    } = props;

    const editingRoadFacilities = roadFacilityMode !== 0;
    const focusDisabledKey = vanillaRefs.FOCUS_DISABLED;
    const FocusDisabledComp = vanillaRefs.FocusDisabled;

    const isBrushMode = sel.selectionMode === BRUSH_SELECTION_MODE;
    const isBrushDrawing = sel.brushDrawing;
    const isPolyDraft = sel.selectionMode === 1 && sel.polygonVertexCount > 0;
    const isFreehandLive = sel.freehandDrawing;
    const isDrafting = sel.dragging || isBrushDrawing || isPolyDraft || isFreehandLive;
    const preparingDeletion = sel.notice === "deletion_preparing";
    const hasPending = !isDrafting && sel.pending && sel.count > 0;
    const hasInterruptedDeletion = sel.interruptedDeletionCount > 0;
    const partialUndo = sel.partialUndo;
    const [covered, uncovered, estimateReason] = sel.coverageEstimate.split("|");
    const [submitted, observed, review, pending, history, saved, failure, operation] = sel.deletionResult.split("|");
    const historyText: Record<string, string> = {
        saved: t("BulkDelete.HistorySaved", "History saved {0}"),
        partial: t("BulkDelete.HistoryPartial", "Partial history · saved {0}"),
        unknown: t("BulkDelete.HistoryUnknown", "History save unconfirmed"),
        none: t("BulkDelete.HistoryNone", "No undo history"),
    };
    const reasons: Record<string, string> = {
        dynamic_targets: t("BulkDelete.TrafficNotRecorded", "Moving targets such as vehicles and pedestrians cannot be restored."),
        capacity_limit: t("BulkDelete.CoverageLimit", "Snapshot limit or unsupported assets."),
        offline: t("BulkDelete.CoverageOffline", "Undo service offline."),
        unavailable: t("BulkDelete.CoverageUnavailable", "Coverage unavailable. Recheck before deletion."),
        capture_failed: t("BulkDelete.CoverageUnavailable", "Coverage unavailable. Recheck before deletion."),
    };
    const coverage = (yes: string, no: string, reason: string) => [
        t("BulkDelete.CoverageEstimate", "Estimated undo entries {0} · Uncovered {1}")
            .replace("{0}", yes).replace("{1}", no),
        reasons[reason],
    ].filter(Boolean).join(" ");
    const captureFailed = partialUndo.reason === "capture_failed" || partialUndo.capturedCount === 0;
    const showConfirmation = hasPending && !sel.selectionProtected &&
        (!hasInterruptedDeletion || sel.reviewingInterruptedDeletion);
    const canConfirm = showConfirmation && sel.compatCanSubmit && !sel.undoBusy && !modalOpen && !preparingDeletion;
    const directDelete = !isBrushMode && sel.shapeMode !== BRUSH_SELECTION_MODE &&
        !editingRoadFacilities && !sel.confirm && sel.compatCanSubmit &&
        !sel.undoBusy && !hasInterruptedDeletion && !partialUndo.required;
    const canConfirmWithEnter = canConfirm && !directDelete && !partialUndo.required;
    const canConfirmPartialUndo = canConfirm && Number.isSafeInteger(partialUndo.revision) &&
        partialUndo.revision >= 0;

    React.useEffect(() => {
        if (!active || !hasPending || modalOpen || preparingDeletion) {
            return;
        }
        const onKeyDown = (e: KeyboardEvent) => {
            const target = e.target as HTMLElement;
            if (e.isComposing || e.keyCode === 229 ||
                (target && (target.tagName === "INPUT" || target.tagName === "TEXTAREA" || target.isContentEditable))) {
                return;
            }
            if (e.key === "Enter" || e.code === "Enter" || e.code === "NumpadEnter") {
                if (canConfirmWithEnter) {
                    e.preventDefault();
                    e.stopPropagation();
                    if (!e.repeat) {
                        confirmDelete();
                    }
                }
            } else if (e.key === "Escape" || e.code === "Escape") {
                e.preventDefault();
                e.stopPropagation();
                if (!e.repeat) {
                    clearSelection();
                }
            }
        };
        window.addEventListener("keydown", onKeyDown, true);
        return () => window.removeEventListener("keydown", onKeyDown, true);
    }, [active, hasPending, modalOpen, preparingDeletion, canConfirmWithEnter]);

    if (!active) return null;

    const breakdownItems: { key: string; label: string; count: number; dotClass?: string }[] = [];
    if (sel.counts.residential > 0) {
        breakdownItems.push({ key: "residential", label: t("BulkDelete.FilterResidential", "Residential"), count: sel.counts.residential, dotClass: styles.tagDotRes });
    }
    if (sel.counts.commercial > 0) {
        breakdownItems.push({ key: "commercial", label: t("BulkDelete.FilterCommercial", "Commercial"), count: sel.counts.commercial, dotClass: styles.tagDotCom });
    }
    if (sel.counts.industrial > 0) {
        breakdownItems.push({ key: "industrial", label: t("BulkDelete.FilterIndustrial", "Industrial"), count: sel.counts.industrial, dotClass: styles.tagDotInd });
    }
    if (sel.counts.office > 0) {
        breakdownItems.push({ key: "office", label: t("BulkDelete.FilterOffice", "Office"), count: sel.counts.office, dotClass: styles.tagDotOff });
    }
    if (sel.counts.buildings > 0) {
        breakdownItems.push({ key: "buildings", label: t("BulkDelete.FilterOtherBuildings", "Service/Other"), count: sel.counts.buildings, dotClass: styles.tagDotOther });
    }
    if (sel.counts.networks > 0) {
        breakdownItems.push({
            key: "networks",
            label: editingRoadFacilities ? roadFacilityLabel(roadFacilityMode, t) : t("BulkDelete.FilterNetworks", "Roads/Nets"),
            count: sel.counts.networks,
        });
    }
    if (sel.counts.trees > 0) {
        breakdownItems.push({ key: "trees", label: t("BulkDelete.FilterTrees", "Trees"), count: sel.counts.trees });
    }
    if (sel.counts.props > 0) {
        breakdownItems.push({ key: "props", label: t("BulkDelete.FilterProps", "Props"), count: sel.counts.props });
    }
    if (sel.counts.decals > 0) {
        breakdownItems.push({ key: "decals", label: t("BulkDelete.FilterDecals", "Decals"), count: sel.counts.decals });
    }
    if (sel.counts.areas > 0) {
        breakdownItems.push({ key: "areas", label: t("BulkDelete.FilterAreas", "Surfaces"), count: sel.counts.areas });
    }
    if (sel.counts.moving > 0) {
        breakdownItems.push({ key: "moving", label: t("BulkDelete.FilterMoving", "Vehicles"), count: sel.counts.moving });
    }

    const unitCells = t("BulkDelete.UnitCells", "cells");
    const unitSqM = t("BulkDelete.UnitSqMeters", "m²");
    const unitVertices = t("BulkDelete.UnitVertices", "pts");
    const dimensionPillNode = (
        <MarqueeDimensionPill unitCells={unitCells} unitSqM={unitSqM} unitVertices={unitVertices} />
    );

    const filterHintBanner = !hasAnyFilter ? (
        <div className={styles.importantWarnBanner}>
            <span>{t("BulkDelete.WarnNoFilters", "All filters are off — drag will select nothing.")}</span>
        </div>
    ) : underground && !hasUndergroundFilter ? (
        <div className={styles.infoHintBanner}>
            <span>
                {t("BulkDelete.WarnUndergroundNoFilter", "Underground view: enable Roads/Nets or Vehicles to target pipes and tunnels.")}
            </span>
        </div>
    ) : null;

    const livePreviewLabel = sel.livePreviewStatus > 0
        ? (sel.livePreviewStatus === 2
            ? t("BulkDelete.LivePreviewPartialCount", "Previewed {0} (partial)")
            : t("BulkDelete.LivePreviewCount", "Previewed {0}")).replace("{0}", String(sel.count))
        : null;
    const livePreviewBadge = livePreviewLabel && <span className={styles.dimensionPill}>{livePreviewLabel}</span>;

    const polygonCapBanner = sel.polygonVertexLimitReached ? (
        <div className={styles.vertexCapBanner}>
            <span>
                {t("BulkDelete.PolygonVertexCapWarn", "Polygon vertex cap ({0}) reached — close shape or undo a vertex.")
                    .replace("{0}", String(sel.polygonVertexLimit || 64))}
            </span>
        </div>
    ) : null;

    const polygonSnapBanner =
        sel.polygonSnapActive && !sel.dragging ? (
            <div className={styles.polygonSnapBanner}>
                <span>{t("BulkDelete.PolygonSnapReady", "Snapped to start — click or press Enter to close polygon")}</span>
            </div>
        ) : null;

    const shapeInvalidBanner =
        sel.shapeInvalid && !isDrafting ? (
            <div className={styles.shapeInvalidBanner}>
                <span>{t("BulkDelete.ShapeInvalidWarn", "Selection area too small (< 1 m²) or degenerate — shape discarded.")}</span>
            </div>
        ) : null;

    const shapeSimplifiedBanner =
        sel.shapeSimplified && sel.shapeOriginalVertexCount > 0 ? (
            <div className={styles.infoHintBanner}>
                <span>
                    {t("BulkDelete.ShapeSimplifiedNotice", "Simplified: {0} raw pts → {1} vertices")
                        .replace("{0}", String(sel.shapeOriginalVertexCount))
                        .replace("{1}", String(sel.polygonVertexCount))}
                </span>
            </div>
        ) : null;

    const idleCompactHint = isBrushMode
        ? t("BulkDelete.HintBrushIdle", "Click or drag with the left mouse button to paint a selection.")
        : editingRoadFacilities
        ? t("BulkDelete.RoadFacilitySelectHint", "Draw around the feature you want to remove.")
        : directDelete
        ? t("BulkDelete.HintConfirmOffIdle", "Confirm OFF: Drag and release to delete directly (no secondary confirmation)")
        : sel.selectionMode === 1
        ? t("BulkDelete.HintCompactPolygonIdle", "Click to add vertices · Click start / Enter to close · Right-click/Backspace undo")
        : sel.selectionMode === 2
        ? t("BulkDelete.HintCompactFreehandIdle", "Hold left mouse button and drag to draw stroke · Release to close")
        : t("BulkDelete.HintCompactIdle", "LMB Drag • RMB Exit");

    const footerContent = (
        <div className={styles.panelFooter} onWheel={(event) => event.stopPropagation()}>
            <div className={styles.activeFooter}>
                {sel.undoBusy && !modalOpen && (
                    <div className={styles.importantWarnBanner} role="status">
                        {t("BulkDelete.UndoBridgeBusy", "Finish or stop the current undo before deleting.")}
                    </div>
                )}
                {polygonCapBanner}
                {polygonSnapBanner}
                {shapeInvalidBanner}
                {shapeSimplifiedBanner}
                {hasInterruptedDeletion && !preparingDeletion && !isDrafting && (
                    <div className={styles.interruptedCard}>
                        <span className={styles.interruptedSummaryText}>
                            {sel.reviewingInterruptedDeletion
                                ? t("BulkDelete.ReviewingRemaining", "Review the remaining targets below. Only the targets shown below will be submitted when you confirm.")
                                : t("BulkDelete.InterruptedSummary", "Demolition paused — {0} target(s) remaining.").replace("{0}", String(sel.interruptedDeletionCount))}
                        </span>
                        <div className={styles.actionsRow}>
                            {!sel.reviewingInterruptedDeletion && !partialUndo.required && (
                                <Button
                                    variant="flat"
                                    className={styles.continueDeleteBtn}
                                    disabled={sel.undoBusy || (!sel.interruptedReviewRequired && !sel.compatCanSubmit)}
                                    focusKey={focusDisabledKey}
                                    onSelect={sel.interruptedReviewRequired ? reviewInterruptedDeletion : continueInterruptedDeletion}
                                >
                                    {sel.interruptedReviewRequired
                                        ? t("BulkDelete.ReviewRemainingBtn", "Review remaining")
                                        : t("BulkDelete.ContinueInterruptedBtn", "Delete Now ({0})").replace("{0}", String(sel.interruptedDeletionCount))}
                                </Button>
                            )}
                            <Button
                                variant="flat"
                                className={styles.keepBuildingsBtn}
                                focusKey={focusDisabledKey}
                                onSelect={discardInterruptedDeletion}
                            >
                                {t("BulkDelete.KeepBuildingsBtn", "Keep Buildings")}
                            </Button>
                        </div>
                    </div>
                )}
                {sel.modConflict && (
                    <div className={styles.importantWarnBanner} role="alert">
                        {t("BulkDelete.ModConflict", "A duplicate or legacy mod is loaded. Keep one copy and disable the old bundled version.")}
                    </div>
                )}
                {!hasPending && !isDrafting && sel.deletionResult && !editingRoadFacilities && (
                    <div className={history === "unknown" || failure !== "none" || Number(review) > 0
                        ? styles.importantWarnBanner : styles.infoHintBanner} role="status">
                        {t("BulkDelete.ResultCounts", "Submitted {0} · Observed gone {1} · Not submitted {2} (review {3})")
                            .replace("{0}", submitted).replace("{1}", observed).replace("{2}", pending).replace("{3}", review)}
                        {" · "}{historyText[history]?.replace("{0}", saved)}{" · #"}{operation?.slice(0, 8)}
                    </div>
                )}
                {sel.restoreNotice && (
                    <div
                        className={sel.restoreNotice === "restore_blocked" ? styles.importantWarnBanner : styles.infoHintBanner}
                        role="status"
                    >
                        {sel.restoreNotice === "restore_blocked"
                            ? t("BulkDelete.SelectionRestoreBlocked", "Cannot restore boundary while busy, modal is open, or another operation is active.")
                            : t("BulkDelete.SelectionHistoryEmpty", "No saved marquee boundary in history.")}
                    </div>
                )}

                {isDrafting && !sel.dragging && filterHintBanner}
                {isPolyDraft && (
                    <div className={styles.polygonDraftRow}>
                        <div className={styles.polygonDraftLeft}>
                            <span
                                className={
                                    sel.polygonVertexLimitReached
                                        ? `${styles.polygonVertexPill} ${styles.polygonVertexPillCap}`
                                        : styles.polygonVertexPill
                                }
                            >
                                {t("BulkDelete.PolygonVerticesProgress", "Vertices: {0} / {1}")
                                    .replace("{0}", String(sel.polygonVertexCount))
                                    .replace("{1}", String(sel.polygonVertexLimit))}
                            </span>
                            {livePreviewBadge}
                        </div>
                        <span className={styles.compactHint}>
                            {sel.polygonVertexCount < 3
                                ? t("BulkDelete.HintPolygonNeedMore", "Add at least {0} more vertex(es) before closing").replace("{0}", String(3 - sel.polygonVertexCount))
                                : t("BulkDelete.HintPolygonCloseReady", "Click start or press Enter to close · Right-click/Backspace undoes last vertex")}
                        </span>
                    </div>
                )}

                {isFreehandLive && (
                    <div className={styles.freehandDrawBar}>
                        <div className={styles.freehandBadge}>
                            <div className={styles.freehandDot} />
                            <span>{t("BulkDelete.StatusFreehandDrawing", "Drawing")}</span>
                            {livePreviewBadge}
                            {dimensionPillNode}
                        </div>
                        <span className={styles.compactHint}>
                            {t("BulkDelete.HintCompactFreehandDraw", "Keep dragging to outline the area · Release to close · Esc cancels")}
                        </span>
                    </div>
                )}

                {isBrushDrawing && (
                    <div className={styles.freehandDrawBar}>
                        <div className={styles.freehandBadge}>
                            <div className={styles.freehandDot} />
                            <span>{t("BulkDelete.StatusBrushDrawing", "Painting")}</span>
                            {livePreviewBadge}
                        </div>
                        <span className={styles.compactHint}>
                            {t("BulkDelete.HintBrushDrawing", "Release to lock this stroke. Press Esc to cancel it.")}
                        </span>
                    </div>
                )}

                {!isDrafting && !hasPending && (
                    <div>
                        {filterHintBanner}
                        {renderSelectionNotice(sel.notice, sel.count, t)}
                        <div className={styles.idleBar}>
                            <div className={underground ? styles.layerBadgeUnderground : styles.layerBadge}>
                                <div className={underground ? styles.statusDotUnderground : styles.statusDot} />
                                <span>
                                    {underground
                                        ? t("BulkDelete.StatusReadyUnderground", "Underground Marquee Ready")
                                        : t("BulkDelete.StatusReadyGround", "Ground Marquee Ready")}
                                </span>
                            </div>
                            <span className={styles.compactHint}>{idleCompactHint}</span>
                        </div>
                        {(sel.hasRetainedSelection || sel.selectionHistoryCount > 0) && (
                            <div className={styles.selectionHistoryActions}>
                                {sel.hasRetainedSelection && (
                                    <Button variant="flat" focusKey={focusDisabledKey} className={styles.secondaryBtn} onSelect={clearSelection}>
                                        {t("BulkDelete.ClearBtn", "Clear")}
                                    </Button>
                                )}
                                {sel.selectionHistoryCount > 0 && (
                                    <Tooltip
                                        tooltip={renderRichTooltip(
                                            t("BulkDelete.RestoreHistoryBtn", "Restore"),
                                            t("BulkDelete.DescRestoreHistory", "Restore recent marquee boundary from history (up to 5 saved).")
                                        )}
                                        delayTime={0}
                                    >
                                        <Button variant="flat" focusKey={focusDisabledKey} className={styles.secondaryBtn} onSelect={restoreLastSelection}>
                                            {t("BulkDelete.RestoreHistoryBtn", "Restore")} ({sel.selectionHistoryCount})
                                        </Button>
                                    </Tooltip>
                                )}
                            </div>
                        )}
                    </div>
                )}

                {sel.dragging && (
                    <div>
                        {filterHintBanner}
                        <div className={styles.summaryHeader}>
                            <div className={styles.summaryLeft}>
                                <div className={underground ? styles.statusDotUnderground : styles.statusDot} />
                                <span className={styles.summaryMainText}>
                                    {livePreviewLabel ?? t("BulkDelete.StatusDragging", "Selecting")}
                                </span>
                                {dimensionPillNode}
                                {sel.cascadeCount > sel.count && (
                                    <span className={styles.cascadePill}>
                                        {sel.cascadeCount} {t("BulkDelete.WithChildrenSuffix", "total w/ children")}
                                    </span>
                                )}
                            </div>
                            <span className={styles.compactHint}>
                                {directDelete
                                    ? t("BulkDelete.HintCompactDragDirect", "Release to delete immediately (Confirm OFF) • RMB Cancel")
                                    : t("BulkDelete.HintCompactDrag", "Release Lock • RMB Cancel")}
                            </span>
                        </div>
                        {sel.countImportant > 0 && (
                            <div className={styles.importantWarnBanner}>
                                <span className={styles.inlineIconText}>
                                    <img src={STAR_ALL_ICON} className={styles.inlineWarnIcon} alt="" />
                                    <span>{t("BulkDelete.ImportantTag", "Important")}</span>
                                </span>
                                <span>{sel.countImportant}</span>
                            </div>
                        )}
                        {breakdownItems.length > 0 && (
                            <div className={styles.breakdownRow}>
                                {breakdownItems.map((item) => (
                                    <div key={item.key} className={styles.breakdownTag}>
                                        {item.dotClass && <div className={item.dotClass} />}
                                        <span>{item.label}</span>
                                        <span className={styles.breakdownTagCount}>{item.count}</span>
                                    </div>
                                ))}
                            </div>
                        )}
                    </div>
                )}

                {hasPending && (
                    <div>
                        <div className={styles.summaryHeader}>
                            <div className={styles.summaryLeft}>
                                <div className={styles.statusDotPending} />
                                <span className={styles.summaryMainText}>
                                    {t("BulkDelete.SelectedLabel", "Selected")}: {sel.count}
                                </span>
                                {dimensionPillNode}
                                {sel.cascadeCount > sel.count && (
                                    <span className={styles.cascadePill}>
                                        {sel.cascadeCount} {t("BulkDelete.WithChildrenSuffix", "total w/ children")}
                                    </span>
                                )}
                                {sel.impactCalculating && (
                                    <span className={styles.calculatingBadge}>
                                        {t("BulkDelete.CalculatingImpact", "Calculating impact...")}
                                    </span>
                                )}
                            </div>
                            {sel.overThreshold && (
                                <span className={styles.warnPill}>
                                    {directDelete
                                        ? t("BulkDelete.LargeDirectNotice", "Large selection (Direct delete)")
                                        : t("BulkDelete.LargeWarning", "Large selection")}
                                </span>
                            )}
                        </div>

                        {sel.countImportant > 0 && (
                            <div className={styles.statusAmberBadge}>
                                <span className={styles.inlineIconText}>
                                    <img src={STAR_ALL_ICON} className={styles.inlineWarnIcon} alt="" />
                                    <span>{t("BulkDelete.ImportantProtectedSummary", "Contains {0} critical/protected building(s) (Confirm required)").replace("{0}", String(sel.countImportant))}</span>
                                </span>
                            </div>
                        )}

                        {breakdownItems.length > 0 && (
                            <div className={styles.breakdownRow}>
                                {breakdownItems.map((item) => (
                                    <div key={item.key} className={styles.breakdownTag}>
                                        {item.dotClass && <div className={item.dotClass} />}
                                        <span>{item.label}</span>
                                        <span className={styles.breakdownTagCount}>{item.count}</span>
                                    </div>
                                ))}
                            </div>
                        )}

                        {sel.pickSimilarArmed && (
                            <div className={styles.pickSimilarBanner}>
                                {t("BulkDelete.PickSimilarArmedHint", "Click an object in the world to keep only the same type inside selection (ESC / RMB to cancel).")}
                            </div>
                        )}
                        {renderSelectionNotice(sel.notice, sel.count, t)}
                        {sel.selectionProtected && (
                            <div className={styles.importantWarnBanner}>
                                {t("BulkDelete.SelectionProtected", "This selection would remove a protected object. Adjust the area or filters.")}
                            </div>
                        )}
                        {!partialUndo.required && !editingRoadFacilities && sel.coverageEstimate && (
                            <div className={Number(uncovered) > 0 ? styles.importantWarnBanner : styles.infoHintBanner} role="status">
                                {coverage(covered, uncovered, estimateReason)}
                            </div>
                        )}
                        {partialUndo.required && (
                            <div className={styles.importantWarnBanner} role="status">
                                {coverage(String(partialUndo.capturedCount), String(partialUndo.uncapturedCount), partialUndo.reason)}
                                {captureFailed && " " + t("BulkDelete.PartialUndoCaptureFailed", "This deletion cannot be undone.")}
                            </div>
                        )}
                        {editingRoadFacilities && (
                            <div className={styles.infoHintBanner}>
                                <span>{sel.facilityHistory
                                    ? t("BulkDelete.FacilityHistory", "Submitted changes will share one undo step.")
                                    : t("BulkDelete.RoadFacilityConfirmHint", "Changes will be made without undo. Use Road Services to restore the feature.")}</span>
                            </div>
                        )}
                        {showConfirmation && (
                            <div className={styles.primaryAction}>
                                {!sel.compatCanSubmit ? (
                                    <Button variant="flat" disabled={true} focusKey={focusDisabledKey} className={styles.confirmBtnPreviewOnly}>
                                        {sel.compatTier === "preview_only"
                                            ? t("BulkDelete.PreviewOnlyNotice", "Preview only (Target game version pending verification)")
                                            : t("BulkDelete.CompatUnavailableNotice", "Deletion unavailable in this build")}
                                    </Button>
                                ) : partialUndo.required ? (
                                    <Button
                                        variant="flat"
                                        focusKey={focusDisabledKey}
                                        className={canConfirmPartialUndo ? styles.confirmBtn : styles.confirmBtnPreviewOnly}
                                        disabled={!canConfirmPartialUndo}
                                        onSelect={canConfirmPartialUndo ? () => confirmPartialUndoDelete(partialUndo.revision) : undefined}
                                    >
                                        {captureFailed
                                            ? t("BulkDelete.ConfirmWithoutUndoBtn", "Delete without undo")
                                            : t("BulkDelete.ConfirmPartialUndoBtn", "Delete with partial undo")} ({sel.count})
                                    </Button>
                                ) : (
                                    <div className={styles.primaryConfirmGroup}>
                                        <Button
                                            variant="flat"
                                            focusKey={focusDisabledKey}
                                            className={canConfirm ? styles.confirmBtn : styles.confirmBtnPreviewOnly}
                                            disabled={!canConfirm}
                                            onSelect={canConfirm ? confirmDelete : undefined}
                                        >
                                            {editingRoadFacilities
                                                ? t("BulkDelete.RoadFacilityConfirm", "Remove {0}").replace("{0}", roadFacilityLabel(roadFacilityMode, t))
                                                : sel.skipReview
                                                ? t("BulkDelete.ConfirmSkipReviewBtn", "Delete Directly (No Review)")
                                                : t("BulkDelete.ConfirmBtn", "Confirm deletion")} ({sel.count}){canConfirmWithEnter && " [Enter]"}
                                        </Button>
                                        {canConfirm && !editingRoadFacilities && !sel.skipReview && (
                                            <Tooltip
                                                tooltip={renderRichTooltip(
                                                    t("BulkDelete.ConfirmSkipReviewBtn", "Delete Directly (No Review)"),
                                                    t("BulkDelete.DescConfirmSkipReviewBtn", "Execute batch deletion without pausing mid-way for target-change re-review.")
                                                )}
                                                delayTime={0}
                                            >
                                                <Button
                                                    variant="flat"
                                                    focusKey={focusDisabledKey}
                                                    className={styles.skipReviewBtn}
                                                    onSelect={confirmSkipReviewDelete}
                                                >
                                                    <img src={SKIP_REVIEW_ICON} className={styles.inlineBtnIcon} alt="" />
                                                    <span>{t("BulkDelete.ConfirmSkipReviewBtn", "Delete Directly (No Review)")}</span>
                                                </Button>
                                            </Tooltip>
                                        )}
                                    </div>
                                )}
                            </div>
                        )}
                        <div className={styles.actionsRow}>
                            {!editingRoadFacilities && !sel.undoBusy && !sel.reviewingInterruptedDeletion && (
                                <Tooltip
                                    tooltip={renderRichTooltip(
                                        t("BulkDelete.PickSimilarBtn", "Match Same"),
                                        isPolyDraft
                                            ? t("BulkDelete.PickSimilarBlockedPolygon", "Match Same is unavailable while drawing a polygon — finish or cancel the polygon draft first.")
                                            : t("BulkDelete.DescPickSimilarBtn", "Arm one-shot pick mode, then click any object in the world to keep only objects of the same prefab and category inside the current selection.")
                                    )}
                                    delayTime={0}
                                >
                                    <Button
                                        variant="flat"
                                        disabled={isPolyDraft}
                                        focusKey={focusDisabledKey}
                                        className={`${sel.pickSimilarArmed ? styles.pickSimilarBtnArmed : styles.pickSimilarBtn} ${isPolyDraft ? styles.pickSimilarBtnDisabled : ""}`}
                                        onSelect={() => {
                                            if (!isPolyDraft) togglePickSimilar();
                                        }}
                                    >
                                        {t("BulkDelete.PickSimilarBtn", "Match Same")}
                                    </Button>
                                </Tooltip>
                            )}
                            <Button variant="flat" focusKey={focusDisabledKey} className={styles.secondaryBtn} onSelect={clearSelection}>
                                {t("BulkDelete.ClearBtn", "Clear")}{!preparingDeletion && " [Esc]"}
                            </Button>
                            {!editingRoadFacilities && (
                                <Tooltip
                                    tooltip={renderRichTooltip(
                                        t("BulkDelete.ImpactReportBtn", "Impact Report"),
                                        t("BulkDelete.DescImpactReport", "View grouped prefab impact breakdown before deleting.")
                                    )}
                                    delayTime={0}
                                >
                                    <Button
                                        variant="flat"
                                        focusKey={focusDisabledKey}
                                        className={styles.secondaryBtn}
                                        onSelect={() => setImpactReportOpen(!sel.impactReportRaw)}
                                    >
                                        {t("BulkDelete.ImpactReportBtn", "Impact Report")}
                                    </Button>
                                </Tooltip>
                            )}
                            <Button variant="flat" focusKey={focusDisabledKey} className={styles.secondaryBtn} onSelect={switchFromBulldoze}>
                                {t("BulkDelete.CloseBtn", "Single")}
                            </Button>
                        </div>
                        {!!sel.impactReportRaw && (
                            <ImpactReportCard raw={sel.impactReportRaw} t={t} onClose={() => setImpactReportOpen(false)} />
                        )}
                    </div>
                )}
            </div>
        </div>
    );

    if (FocusDisabledComp) {
        return <FocusDisabledComp disabled={true}>{footerContent}</FocusDisabledComp>;
    }
    return footerContent;
}

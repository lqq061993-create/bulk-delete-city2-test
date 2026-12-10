import React from "react";
import ReactDOM from "react-dom";
import { Button } from "cs2/ui";
import {
    cancelImportantModal,
    confirmImportantDelete,
    excludeImportant,
    useMarqueeModalState,
} from "./bindings";
import { vanillaRefs } from "./vanilla-refs";
import { STAR_ALL_ICON } from "./marquee-shared";
import styles from "./bulldoze-marquee-section.module.scss";

export function ImportantConfirmModal(props: {
    className?: string;
    t: (id: string, fallback: string) => string;
}): JSX.Element {
    const sel = useMarqueeModalState();
    const { t } = props;
    const focusDisabledKey = vanillaRefs.FOCUS_DISABLED;
    const canConfirm = sel.compatCanSubmit && !sel.undoBusy && !sel.selectionProtected && !sel.partialUndoRequired;
    const title = t("BulkDelete.ModalTitle", "Important Buildings Detected");

    React.useEffect(() => {
        const onKeyDown = (e: KeyboardEvent) => {
            if (e.key === "Enter" || e.code === "Enter" || e.code === "NumpadEnter") {
                e.preventDefault();
                e.stopPropagation();
                if (!e.repeat && canConfirm) {
                    confirmImportantDelete();
                }
            } else if (e.key === "Escape" || e.code === "Escape") {
                e.preventDefault();
                e.stopPropagation();
                if (!e.repeat) {
                    cancelImportantModal();
                }
            }
        };
        window.addEventListener("keydown", onKeyDown, true);
        return () => window.removeEventListener("keydown", onKeyDown, true);
    }, [canConfirm]);

    let overflowCount = 0;
    const parsedItems: {
        key: string;
        kind: "service" | "unique" | "signature";
        kindLabel: string;
        name: string;
    }[] = [];

    if (sel.importantListRaw) {
        const lines = sel.importantListRaw.split("\n");
        for (let idx = 0; idx < lines.length; idx++) {
            const line = lines[idx];
            if (!line || line.trim().length === 0) {
                continue;
            }
            const parts = line.split("|");
            const kindCode = parts[0] ?? "S";
            if (kindCode === "MORE") {
                overflowCount = Number(parts[1]) || 0;
                continue;
            }
            const name = parts.slice(1).join("|") || "Building";
            let kind: "service" | "unique" | "signature" = "service";
            let kindLabel = t("BulkDelete.ImportantService", "Service");
            if (kindCode === "U" || kindCode === "unique") {
                kind = "unique";
                kindLabel = t("BulkDelete.ImportantUnique", "Unique");
            } else if (kindCode === "L" || kindCode === "signature") {
                kind = "signature";
                kindLabel = t("BulkDelete.ImportantSignature", "Signature");
            }
            parsedItems.push({ key: `${idx}-${name}`, kind, kindLabel, name });
        }
    }

    const modalNode = (
        <div className={props.className ? `${styles.modalBackdrop} ${props.className}` : styles.modalBackdrop}>
            <div className={styles.modalCard} role="dialog" aria-modal={true} aria-label={title}>
                <div className={styles.modalHeader}>
                    <div className={styles.modalWarnBadge}>
                        <img src={STAR_ALL_ICON} className={styles.inlineWarnIcon} alt="" />
                        <span>{t("BulkDelete.ImportantTag", "Important")} ({sel.countImportant})</span>
                    </div>
                    <div className={styles.modalTitle}>
                        {title}
                    </div>
                </div>
                {sel.notice === "changed" && (
                    <div className={styles.importantWarnBanner}>
                        {t("BulkDelete.SelectionChanged", "The affected objects changed. Review the selection before confirming again.")}
                    </div>
                )}
                {!sel.compatCanSubmit && (
                    <div className={styles.importantWarnBanner}>
                        {sel.compatTier === "preview_only"
                            ? t("BulkDelete.PreviewOnlyNotice", "Current game build is in preview mode — deletion is disabled pending write verification.")
                            : t("BulkDelete.CompatUnavailableNotice", "Deletion is unavailable in this build.")}
                    </div>
                )}
                {sel.undoBusy && (
                    <div className={styles.importantWarnBanner} role="status">
                        {t("BulkDelete.UndoBridgeBusy", "Finish or stop the current undo before deleting.")}
                    </div>
                )}
                <div className={styles.modalSubtitle}>
                    {t(
                        "BulkDelete.ModalSubtitle",
                        "The selection contains critical city buildings. Please confirm before demolishing:"
                    )}
                </div>

                <div className={styles.modalStatsRow}>
                    {sel.countService > 0 && (
                        <div className={`${styles.modalStatPill} ${styles.modalStatPillService}`}>
                            {t("BulkDelete.ImportantService", "Service")}: {sel.countService}
                        </div>
                    )}
                    {sel.countUnique > 0 && (
                        <div className={`${styles.modalStatPill} ${styles.modalStatPillUnique}`}>
                            {t("BulkDelete.ImportantUnique", "Unique")}: {sel.countUnique}
                        </div>
                    )}
                    {sel.countSignature > 0 && (
                        <div className={`${styles.modalStatPill} ${styles.modalStatPillSignature}`}>
                            {t("BulkDelete.ImportantSignature", "Signature")}: {sel.countSignature}
                        </div>
                    )}
                </div>

                {(parsedItems.length > 0 || overflowCount > 0) && (
                    <div className={styles.modalListBox}>
                        {parsedItems.map((item, idx) => {
                            const kindClass =
                                item.kind === "unique"
                                    ? styles.modalItemKindUnique
                                    : item.kind === "signature"
                                    ? styles.modalItemKindSignature
                                    : styles.modalItemKindService;
                            const rowClass =
                                idx % 2 === 1
                                    ? `${styles.modalListItem} ${styles.modalListItemAlt}`
                                    : styles.modalListItem;
                            return (
                                <div key={item.key} className={rowClass}>
                                    <span className={styles.modalItemName}>{item.name}</span>
                                    <span className={`${styles.modalItemKind} ${kindClass}`}>{item.kindLabel}</span>
                                </div>
                            );
                        })}
                        {overflowCount > 0 && (
                            <div className={styles.modalMoreRow}>
                                +{overflowCount} {t("BulkDelete.MoreImportantItems", "more important buildings")}
                            </div>
                        )}
                    </div>
                )}

                <div className={styles.modalActions}>
                    <Button
                        variant="flat"
                        focusKey={focusDisabledKey}
                        className={styles.modalCancelBtn}
                        onSelect={cancelImportantModal}
                    >
                        {t("BulkDelete.ModalCancelBtn", "Cancel")} [Esc]
                    </Button>
                    <Button
                        variant="flat"
                        focusKey={focusDisabledKey}
                        className={styles.modalExcludeBtn}
                        disabled={sel.undoBusy}
                        onSelect={excludeImportant}
                    >
                        {t("BulkDelete.ModalExcludeBtn", "Exclude Important")}
                    </Button>
                    {!sel.compatCanSubmit ? (
                        <Button
                            variant="flat"
                            disabled={true}
                            focusKey={focusDisabledKey}
                            className={styles.confirmBtnPreviewOnly}
                        >
                            {sel.compatTier === "preview_only"
                                ? t("BulkDelete.PreviewOnlyNotice", "Preview only")
                                : t("BulkDelete.CompatUnavailableNotice", "Deletion unavailable")}
                        </Button>
                    ) : (
                        <Button
                            variant="flat"
                            disabled={!canConfirm}
                            focusKey={focusDisabledKey}
                            className={styles.modalDangerBtn}
                            onSelect={canConfirm ? confirmImportantDelete : undefined}
                        >
                            {t("BulkDelete.ModalConfirmBtn", "Confirm Demolish")} ({sel.count}){canConfirm && " [Enter]"}
                        </Button>
                    )}
                </div>
            </div>
        </div>
    );

    if (typeof document !== "undefined" && document.body) {
        return ReactDOM.createPortal(modalNode, document.body);
    }
    return modalNode;
}

const assert = require("node:assert/strict");
const { existsSync, readFileSync } = require("node:fs");
const path = require("node:path");
const test = require("node:test");
const React = require("react");
const ts = require("typescript");

const root = process.env.BULK_DELETE_UI_TEST_ROOT || path.resolve(__dirname, "../..");
const mods = path.join(root, "ui/src/mods");

// Exercise the real browser components and bindings with stand-ins for Cohtml's
// value transport and game controls. The same tests can target the former UI.
function fixture(initialValues, componentName, props = {}) {
    const values = { pending: true, count: 3, compatCanSubmit: true, ...initialValues };
    const calls = [];
    const modules = new Map();
    let keyDown;
    const window = {
        addEventListener(type, callback) {
            if (type === "keydown") keyDown = callback;
        },
    };
    function Button() {}
    function Tooltip() {}
    const api = {
        bindValue: (_group, key, fallback) => ({ key, fallback }),
        useValue: ({ key, fallback }) => values[key] ?? fallback,
        trigger: (_group, command, ...args) => calls.push([command, ...args]),
    };
    const externals = {
        "cs2/api": api,
        "cs2/ui": { Button, Tooltip },
        react: {
            ...React,
            useEffect: (effect) => effect(),
        },
    };

    function load(file) {
        if (modules.has(file)) return modules.get(file);
        const exports = {};
        const { outputText } = ts.transpileModule(readFileSync(file, "utf8"), {
            fileName: file,
            compilerOptions: {
                jsx: ts.JsxEmit.ReactJSX,
                module: ts.ModuleKind.CommonJS,
                target: ts.ScriptTarget.ES2020,
                esModuleInterop: true,
            },
        });
        const importModule = (request) => {
            if (request.endsWith(".scss")) return {};
            if (request.endsWith(".svg")) return request;
            if (request.startsWith(".")) {
                const stem = path.resolve(path.dirname(file), request);
                const dependency = [stem + ".ts", stem + ".tsx"].find(existsSync);
                assert.ok(dependency, `Missing dependency ${request} of ${file}`);
                return load(dependency);
            }
            return externals[request] || require(request);
        };
        new Function("require", "exports", "window", outputText)(importModule, exports, window);
        modules.set(file, exports);
        return exports;
    }

    const [component, file] = componentName === "modal"
        ? ["ImportantConfirmModal", "important-confirm-modal.tsx"]
        : componentName === "tile"
        ? ["ModeToolButton", "marquee-shared.tsx"]
        : componentName === "header"
        ? ["MarqueeHeader", "marquee-header.tsx"]
        : ["MarqueeFooter", "marquee-footer.tsx"];
    const tree = load(path.join(mods, file))[component]({
        active: true,
        hasAnyFilter: true,
        roadFacilityMode: 0,
        t: (_key, fallback) => fallback,
        ...props,
    });
    const buttons = [];
    const text = [];
    function visit(node) {
        if (Array.isArray(node)) {
            node.forEach(visit);
        } else if (typeof node === "string" || typeof node === "number") {
            text.push(node);
        } else if (React.isValidElement(node)) {
            if (node.type === Button) {
                buttons.push({ ...node.props, text: React.Children.toArray(node.props.children)
                    .filter(child => typeof child === "string" || typeof child === "number").join("") });
            }
            visit(node.props.children);
        }
    }
    visit(tree);

    return {
        calls,
        text: text.join(" "),
        button(prefix) {
            return buttons.find(({ text }) => text.startsWith(prefix));
        },
        enter() {
            keyDown?.({ key: "Enter", preventDefault() {}, stopPropagation() {} });
        },
        escape() {
            keyDown?.({ key: "Escape", preventDefault() {}, stopPropagation() {} });
        },
    };
}

const partial = {
    partialUndoRequired: true,
    partialUndoRevision: 7,
    partialUndoCapturedCount: 2,
    partialUndoUncapturedCount: 1,
    partialUndoReason: "capacity_limit",
};

test("a same-type miss preserves explicit partial undo and Enter cannot accept it", () => {
    const ui = fixture({ ...partial, selectionNotice: "similar_no_match" });
    const button = ui.button("Delete with partial undo");
    assert.ok(button && !button.disabled);
    assert.equal(ui.button("Confirm deletion"), undefined);
    ui.enter();
    assert.deepEqual(ui.calls, []);
    button.onSelect();
    assert.deepEqual(ui.calls, [["confirmPartialUndo", 7]]);
});

test("a stale coverage notice cannot arm partial confirmation for a new selection", () => {
    const ui = fixture({ selectionNotice: "undo_capture_limit|7" });
    assert.equal(ui.button("Delete with partial undo"), undefined);
    assert.ok(ui.button("Confirm deletion"));
    ui.enter();
    assert.deepEqual(ui.calls, [["confirm"]]);
});

test("capture failure requires explicit deletion without undo", () => {
    const ui = fixture({ ...partial, partialUndoReason: "capture_failed" });
    const button = ui.button("Delete without undo");
    assert.ok(button && !button.disabled);
    button.onSelect();
    assert.deepEqual(ui.calls, [["confirmPartialUndo", 7]]);
});

test("traffic requires explicit consent and a selection with no coverage never promises partial undo", () => {
    for (const captured of [0, 1]) {
        const ui = fixture({ ...partial, partialUndoReason: "dynamic_targets", partialUndoCapturedCount: captured });
        ui.enter();
        assert.deepEqual(ui.calls, []);
        assert.match(ui.text, /vehicles and pedestrians cannot be restored/);
        const button = ui.button(captured ? "Delete with partial undo" : "Delete without undo");
        assert.ok(button && !button.disabled);
        button.onSelect();
        assert.deepEqual(ui.calls, [["confirmPartialUndo", 7]]);
    }
});

test("an interrupted recording stays visible after the submitted selection closes", () => {
    const ui = fixture({ selectionNotice: "undo_record_failed", pending: false, count: 0 });
    assert.match(ui.text, /Undo recording was interrupted/);
});

test("facility history availability and duplicate warnings are visible before submission", () => {
    const withHistory = fixture({ facilityHistory: true, modConflict: true }, "footer", { roadFacilityMode: 1 });
    assert.match(withHistory.text, /one undo step/);
    assert.match(withHistory.text, /duplicate or legacy/i);
    assert.match(fixture({}, "footer", { roadFacilityMode: 2 }).text, /without undo/i);
});

test("a stopped facility run reports both saved and unprocessed edits", () => {
    const ui = fixture({ pending: false, count: 0, selectionNotice: "facility_result|history|12|0|3|1" },
        "footer", { roadFacilityMode: 2 });
    assert.match(ui.text, /Recording changed or failed.*3 unprocessed.*Submitted changes recorded/);
});

test("bridge activity disables pending, partial, and important confirmations", () => {
    for (const [values, component, label] of [
        [{}, "footer", "Confirm deletion"],
        [partial, "footer", "Delete with partial undo"],
        [{}, "modal", "Confirm Demolish"],
    ]) {
        const ui = fixture({ ...values, undoBusy: true }, component);
        assert.equal(ui.button(label)?.disabled, true, label);
        ui.enter();
        assert.deepEqual(ui.calls, [], label);
    }
});

test("important and facility confirmations keep their Enter behavior", () => {
    const modal = fixture({}, "modal");
    assert.ok(modal.button("Confirm Demolish"));
    modal.enter();
    assert.deepEqual(modal.calls, [["confirmImportant"]]);
    const facility = fixture({}, "footer", { roadFacilityMode: 1 });
    assert.ok(facility.button("Remove"));
    facility.enter();
    assert.deepEqual(facility.calls, [["confirm"]]);
});

test("brush selections require confirmation after the stroke even with direct delete enabled", () => {
    const brush = { selectionMode: 3, shapeMode: 3, optConfirm: false };
    const drawing = fixture({ ...brush, brushDrawing: true });
    assert.match(drawing.text, /Painting/);
    assert.equal(drawing.button("Confirm deletion"), undefined);
    drawing.enter();
    assert.deepEqual(drawing.calls, []);

    const released = fixture(brush);
    assert.ok(released.button("Confirm deletion")?.text.includes("[Enter]"));
    assert.deepEqual(released.calls, []);
    released.enter();
    assert.deepEqual(released.calls, [["confirm"]]);
});

test("drafts show their asset preview without exposing prior deletion controls", () => {
    for (const drawing of [
        { selectionMode: 0, dragging: true },
        { selectionMode: 1, polygonVertexCount: 3 },
        { selectionMode: 2, freehandDrawing: true },
        { selectionMode: 3, brushDrawing: true },
    ]) {
        const preview = fixture({ ...drawing, livePreviewStatus: 2 });
        assert.match(preview.text, /Previewed 3 \(partial\)/);
        assert.equal(preview.button("Confirm deletion"), undefined);
        preview.enter();
        preview.escape();
        assert.deepEqual(preview.calls, []);
    }
    const released = fixture({ selectionMode: 3, shapeMode: 3, livePreviewStatus: 0 });
    assert.doesNotMatch(released.text, /Previewed/);
    assert.ok(released.button("Confirm deletion"));
});

test("demolition preparation blocks repeat confirmation and leaves Escape to the game tool", () => {
    const ui = fixture({ selectionNotice: "deletion_preparing" });
    assert.match(ui.text, /Preparing demolition/);
    const button = ui.button("Confirm deletion");
    assert.ok(button?.disabled);
    assert.equal(button.onSelect, undefined);
    ui.enter();
    ui.escape();
    assert.deepEqual(ui.calls, []);
});

test("the toolbar can switch styles in either direction without changing the selection mode", () => {
    for (const gameStyle of [false, true]) {
        const ui = fixture({ whiteGlass: false }, "header", { gameStyle, selectionMode: 3, activeTab: "targets" });
        const classic = ui.button("Prism");
        const nativeStyle = ui.button("Game style");
        assert.equal(classic?.["aria-pressed"], !gameStyle);
        assert.equal(nativeStyle?.["aria-pressed"], gameStyle);
        assert.equal(ui.button("Brush")?.selected, true);
        (gameStyle ? classic : nativeStyle).onSelect();
        assert.deepEqual(ui.calls, [["setGameStyle", !gameStyle]]);
    }
});

test("white glass is the default, and all three themes remain selectable", () => {
    const ui = fixture({}, "header", { gameStyle: false, selectionMode: 2 });
    assert.equal(ui.button("Frost")?.["aria-pressed"], true);
    assert.equal(ui.button("Prism")?.["aria-pressed"], false);
    assert.equal(ui.button("Stroke")?.selected, true);
    ui.button("Prism").onSelect();
    assert.deepEqual(ui.calls, [["setGameStyle", false]]);
    const game = fixture({ whiteGlass: true }, "header", { gameStyle: true });
    assert.equal(game.button("Game style")?.["aria-pressed"], true);
    assert.equal(game.button("Frost")?.["aria-pressed"], false);
    game.button("Frost").onSelect();
    assert.deepEqual(game.calls, [["setWhiteGlass"]]);
});

test("labeled filter buttons preserve Alt-click and block input when disabled", () => {
    for (const disabled of [true, false]) {
        const calls = [];
        const ui = fixture({}, "tile", {
            selected: true, disabled, captionIcon: "tree.svg",
            tooltipTitle: "Trees", tooltipDesc: "Filter trees",
            onSelect: event => calls.push(event.altKey),
        });
        const button = ui.button("");
        assert.equal(button.selected, true);
        assert.equal(button.disabled, disabled);
        assert.match(ui.text, /Trees/);
        button.onSelect({ altKey: true });
        assert.deepEqual(calls, disabled ? [] : [true]);
    }
});

test("preview mode disables submitting remaining targets and still allows review", () => {
    const held = { pending: false, compatTier: "preview_only", compatCanSubmit: false, interruptedDeletionCount: 8 };
    assert.equal(fixture(held).button("Delete Now")?.disabled, true);

    const review = fixture({ ...held, interruptedReviewRequired: true, selectionNotice: "changed" });
    const reviewButton = review.button("Review remaining");
    assert.ok(reviewButton && !reviewButton.disabled);
    reviewButton.onSelect();
    assert.deepEqual(review.calls, [["reviewInterruptedDeletion"]]);
});

test("selection protection and clear availability are independent of notices", () => {
    const protectedSelection = fixture({ selectionProtected: true, selectionNotice: "similar_no_match" });
    assert.equal(protectedSelection.button("Confirm deletion"), undefined);
    protectedSelection.enter();
    assert.deepEqual(protectedSelection.calls, []);
    assert.ok(fixture({ pending: false, hasRetainedSelection: true, selectionNotice: "changed" }).button("Clear"));
});

test("discarding a remainder displays the number of objects already submitted", () => {
    const ui = fixture({ pending: false, interruptedDeletionCount: 0, selectionNotice: "deletion_remainder_discarded|23" });
    assert.match(ui.text, /Discarded the remaining targets\. 23 objects were already submitted for deletion\./);
    assert.equal(ui.button("Delete Now"), undefined);
});

test("estimates precede confirmation and zero coverage still shows both counts", () => {
    const normal = fixture({ coverageEstimate: "17|0|full", count: 17 });
    assert.match(normal.text, /Estimated undo entries 17 · Uncovered 0/);
    const offline = fixture({ coverageEstimate: "0|3|offline" });
    assert.match(offline.text, /Uncovered 3.*offline/);
    const lost = fixture({ ...partial, partialUndoReason: "capture_failed",
        partialUndoCapturedCount: 0, partialUndoUncapturedCount: 3, coverageEstimate: "3|0|full" });
    assert.match(lost.text, /Estimated undo entries 0 · Uncovered 3/);
    assert.doesNotMatch(lost.text, /entries 3/);
    lost.enter();
    assert.deepEqual(lost.calls, []);
});

test("after an interrupted submission the footer distinguishes observation and history", () => {
    const ui = fixture({ pending: false, count: 0, interruptedDeletionCount: 1,
        deletionResult: "16|16|1|1|partial|8|record_failed|abcdef123456" });
    assert.match(ui.text, /Submitted 16 · Observed gone 16 · Not submitted 1 \(review 1\)/);
    assert.match(ui.text, /Partial history · saved 8/);
    const failed = fixture({ pending: false, count: 0, deletionResult: "17|17|0|0|unknown|0|finalize_failed|abc" });
    assert.match(failed.text, /History save unconfirmed/);
    assert.doesNotMatch(failed.text, /History saved/);
});

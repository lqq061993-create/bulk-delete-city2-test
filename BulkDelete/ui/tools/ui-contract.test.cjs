const assert = require("node:assert/strict");
const { readdirSync, readFileSync } = require("node:fs");
const path = require("node:path");
const test = require("node:test");

const root = process.env.BULK_DELETE_UI_TEST_ROOT || path.resolve(__dirname, "../..");
const bindings = readFileSync(path.join(root, "ui/src/mods/bindings.ts"), "utf8");
const entry = readFileSync(path.join(root, "ui/src/index.tsx"), "utf8");
const legacy = path.basename(root) === "MarqueeDelete";
const systems = path.join(root, legacy ? "." : "Systems");
const csharp = readdirSync(systems)
    .filter((name) => /^(?:Bulk|Marquee)DeleteUISystem.*\.cs$/.test(name))
    .map((name) => readFileSync(path.join(systems, name), "utf8"))
    .join("\n");

const bridgeValues = [
    "undoBusy",
    "undoCaptureAvailable",
    "partialUndoRequired",
    "partialUndoRevision",
    "partialUndoCapturedCount",
    "partialUndoUncapturedCount",
    "partialUndoReason",
];
const tsValues = [...bindings.matchAll(/bindValue<\w+>\(GROUP, "(\w+)"/g)].map(([, key]) => key);
const csValues = [...csharp.matchAll(/new ValueBinding<\w+>\(Group, "(\w+)"/g)].map(([, key]) => key);
const tsTriggers = [...bindings.matchAll(/trigger\(GROUP, "(\w+)"/g)].map(([, key]) => key);
const csTriggers = [...csharp.matchAll(/new TriggerBinding(?:<[^>]+>)?\(Group, "(\w+)"/g)].map(([, key]) => key);

test("the UI has separate metadata and only extends the two tool options hooks", () => {
    const metadata = JSON.parse(readFileSync(path.join(root, "ui/mod.json"), "utf8"));
    assert.equal(metadata.id, "BulkDelete");
    assert.equal(metadata.displayName, "一次删除多个资产（测试版）");
    const manifest = JSON.parse(readFileSync(path.join(root, "mod.json"), "utf8"));
    assert.match(metadata.version, /^\d+\.\d+\.\d+$/);
    assert.equal(metadata.version, manifest.version);
    assert.deepEqual(metadata.dependencies, []);
    assert.deepEqual(
        [...entry.matchAll(/moduleRegistry\.extend\(\s*\w+,\s*"(\w+)"/g)].map(([, key]) => key),
        ["MouseToolOptions", "useToolOptionsVisible"]
    );
    assert.doesNotMatch(entry, /moduleRegistry\.append\(/);
});

test("the browser and game share BulkDelete bindings without local undo commands", () => {
    assert.match(bindings, /const GROUP = "bulkdelete"/);
    assert.doesNotMatch(bindings, /marqueedelete/i);
    assert.match(csharp, /const string Group = "bulkdelete"/);
    assert.deepEqual(tsValues.filter((key) => /undo/i.test(key)).sort(), bridgeValues.sort());
    assert.deepEqual(csValues.filter((key) => /undo/i.test(key)).sort(), bridgeValues.sort());
    assert.deepEqual(tsTriggers.filter((key) => /undo/i.test(key)), ["confirmPartialUndo"]);
    assert.deepEqual(csTriggers.filter((key) => /undo/i.test(key)), ["confirmPartialUndo"]);
    assert.match(csharp, /new TriggerBinding<int>\(Group, "confirmPartialUndo"/);
    for (const key of [
        ...bridgeValues,
        "compatCanSubmit",
        "selectionProtected",
        "interruptedReviewRequired",
        "hasRetainedSelection",
    ]) {
        assert.ok(tsValues.includes(key), `Missing browser binding ${key}`);
        assert.ok(csValues.includes(key), `Missing game binding ${key}`);
    }
    for (const key of tsValues) {
        assert.ok(csValues.includes(key), `No game binding backs browser value ${key}`);
    }
    for (const key of tsTriggers) {
        assert.ok(csTriggers.includes(key), `No game handler backs browser trigger ${key}`);
    }
});

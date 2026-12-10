using System;
using System.Collections.Generic;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static void TestBatch5bFreehandScanlineAndAllModeTransitions()
        {
            var gate = new EscapeFrameGate();
            var session = new MarqueeToolSession();
            int frame = 1000;

            // 1. Freehand stroke start, >= 2.5m sampling debounce, release auto-close & DP simplify
            session.SetMode(MarqueeSelectionMode.Freehand);
            AssertEqual(MarqueeSelectionMode.Freehand, session.Mode, "Freehand.ModeSet");

            var fStep = MakeStepInput(gate, ++frame, 1.0);
            fStep.LeftPressedThisFrame = true;
            fStep.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            ToolStepResult fStart = session.StepFrame(in fStep);
            AssertEqual(ToolStepOutcome.FreehandStrokeStarted, fStart.Outcome, "Freehand.StrokeStart");
            AssertTrue(session.FreehandDrawing, "Freehand.IsDrawing");
            AssertTrue(session.IsMouseButtonActive, "Freehand.MouseButtonActive");
            AssertEqual(1, session.FreehandDraft.Count, "Freehand.InitialPointCount1");
            int rev1 = session.FreehandDraft.Revision;

            // Move < 2.5m (2.4m) while holding -> ignored
            fStep = MakeStepInput(gate, ++frame, 1.05);
            fStep.LeftStillPressed = true;
            fStep.CursorWorldXZ = new CoordXZ(2.4f, 0f);
            AssertEqual(ToolStepOutcome.FreehandStrokeContinue, session.StepFrame(in fStep).Outcome, "Freehand.ContinueUnder25");
            AssertEqual(1, session.FreehandDraft.Count, "Freehand.DebounceUnder25");
            AssertEqual(rev1, session.FreehandDraft.Revision, "Freehand.RevisionUnchangedUnder25");

            // Move >= 2.5m -> appends sampled points around a 120-sample circle (radius 40m -> 251m circumference / >80 samples)
            const int ringSteps = 100;
            for (int i = 1; i < ringSteps; i++)
            {
                double ang = (2.0 * Math.PI * i) / ringSteps;
                fStep = MakeStepInput(gate, ++frame, 1.1 + i * 0.02);
                fStep.LeftStillPressed = true;
                fStep.CursorWorldXZ = new CoordXZ((float)(40.0 * Math.Cos(ang)), (float)(40.0 * Math.Sin(ang)));
                AssertEqual(ToolStepOutcome.FreehandStrokeContinue, session.StepFrame(in fStep).Outcome, "Freehand.Sample" + i);
            }
            AssertTrue(session.FreehandDraft.Count > 64, "Freehand.SampledOver64RawPoints");
            int rawCaptured = session.FreehandDraft.Count;

            // Release LMB -> auto-closes & simplifies <= 64
            fStep = MakeStepInput(gate, ++frame, 4.0);
            fStep.LeftStillPressed = false;
            fStep.CursorWorldXZ = new CoordXZ(40f, -1f);
            ToolStepResult fDone = session.StepFrame(in fStep);
            AssertEqual(ToolStepOutcome.CompleteFreehandShape, fDone.Outcome, "Freehand.CompleteOnRelease");
            AssertEqual(MarqueeSelectionMode.Freehand, fDone.ClosedShape.Mode, "Freehand.ClosedModeFreehand");
            AssertTrue(fDone.ClosedShape.IsUsable(), "Freehand.ClosedUsable");
            AssertTrue(fDone.ClosedShape.VertexCount <= MarqueeShapeXZ.MaxPolygonVertices, "Freehand.CappedAt64");
            AssertEqual(rawCaptured, fDone.ClosedShape.OriginalVertexCount, "Freehand.OriginalVertexCountPreserved");
            AssertTrue(fDone.ClosedShape.WasVertexLimitApplied, "Freehand.SimplifiedFlagSet");
            AssertTrue(Math.Abs(fDone.ClosedShape.AreaSqMeters - 5026f) < 350f, "Freehand.CircleAreaApprox");
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft && !session.IsBusy, "Freehand.IdleAfterRelease");

            // 2. Degenerate straight-line stroke (< 1 m^2) discards cleanly & resets draft
            fStep = MakeStepInput(gate, ++frame, 5.0);
            fStep.LeftPressedThisFrame = true;
            fStep.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            AssertEqual(ToolStepOutcome.FreehandStrokeStarted, session.StepFrame(in fStep).Outcome, "FreehandDegen.Start");

            for (int k = 1; k <= 5; k++)
            {
                fStep = MakeStepInput(gate, ++frame, 5.0 + k * 0.05);
                fStep.LeftStillPressed = true;
                fStep.CursorWorldXZ = new CoordXZ(k * 4f, 0f);
                session.StepFrame(in fStep);
            }
            fStep = MakeStepInput(gate, ++frame, 5.5);
            fStep.LeftStillPressed = false;
            ToolStepResult fDegen = session.StepFrame(in fStep);
            AssertEqual(ToolStepOutcome.CompleteFreehandShape, fDegen.Outcome, "FreehandDegen.ReleaseEmitsShapeForValidation");
            AssertTrue(!fDegen.ClosedShape.IsUsable(), "FreehandDegen.NotUsableUnder1m2");
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft, "FreehandDegen.CleanReset");

            // 3. Exhaustive state-machine interruptions during Freehand drawing & cross-mode combinations
            void StartActiveFreehandStroke()
            {
                session.SetMode(MarqueeSelectionMode.Freehand);
                var startIn = MakeStepInput(gate, ++frame, 10.0);
                startIn.LeftPressedThisFrame = true;
                startIn.HasPending = true;
                startIn.PressGroundWorldXZ = new CoordXZ(0f, 0f);
                AssertEqual(ToolStepOutcome.FreehandStrokeStarted, session.StepFrame(in startIn).Outcome, "Helper.StartFreehand");
                var moveIn = MakeStepInput(gate, ++frame, 10.1);
                moveIn.LeftStillPressed = true;
                moveIn.HasPending = true;
                moveIn.CursorWorldXZ = new CoordXZ(15f, 0f);
                session.StepFrame(in moveIn);
                var moveIn2 = MakeStepInput(gate, ++frame, 10.2);
                moveIn2.LeftStillPressed = true;
                moveIn2.HasPending = true;
                moveIn2.CursorWorldXZ = new CoordXZ(15f, 15f);
                session.StepFrame(in moveIn2);
                AssertEqual(3, session.FreehandDraft.Count, "Helper.StrokeHas3");
            }

            // 3a. Freehand drawing + ESC -> CancelledActiveInteraction, preserves Pending
            StartActiveFreehandStroke();
            var interrupt = MakeStepInput(gate, ++frame, 11.0);
            interrupt.EscapePressedThisFrame = true;
            interrupt.HasPending = true;
            ToolStepResult escRes = session.StepFrame(in interrupt);
            AssertEqual(ToolStepOutcome.CancelledActiveInteraction, escRes.Outcome, "Freehand.EscCancelsStroke");
            AssertTrue(escRes.ShouldResetHighlights, "Freehand.EscResetsHighlights");
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft, "Freehand.EscClearsDraft");

            // 3b. Freehand drawing + RMB -> CancelledActiveInteraction (does NOT remove entity or exit tool!)
            StartActiveFreehandStroke();
            interrupt = MakeStepInput(gate, ++frame, 12.0);
            interrupt.RightPressedThisFrame = true;
            interrupt.HasPending = true;
            ToolStepResult rmbRes = session.StepFrame(in interrupt);
            AssertEqual(ToolStepOutcome.CancelledActiveInteraction, rmbRes.Outcome, "Freehand.RmbCancelsStroke");
            AssertTrue(rmbRes.ShouldResetHighlights, "Freehand.RmbResetsHighlights");
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft, "Freehand.RmbClearsDraft");

            // 3c. Freehand drawing + Focus Loss -> aborts safely, does not complete on return
            StartActiveFreehandStroke();
            interrupt = MakeStepInput(gate, ++frame, 13.0, allowInput: false);
            interrupt.LeftStillPressed = true;
            ToolStepResult focusRes = session.StepFrame(in interrupt);
            AssertEqual(ToolStepOutcome.None, focusRes.Outcome, "Freehand.FocusLossNoComplete");
            AssertTrue(focusRes.ShouldResetHighlights, "Freehand.FocusLossResetsHighlights");
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft, "Freehand.FocusLossClearsStroke");

            // Restore focus -> stays cleanly idle
            interrupt = MakeStepInput(gate, ++frame, 13.1, allowInput: true);
            interrupt.LeftStillPressed = false;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in interrupt).Outcome, "Freehand.FocusRestoreStaysIdle");

            // 3d. Freehand drawing + ColorModal Open -> aborts stroke safely
            StartActiveFreehandStroke();
            interrupt = MakeStepInput(gate, ++frame, 14.0);
            interrupt.ColorModalOpen = true;
            interrupt.LeftStillPressed = true;
            ToolStepResult colorRes = session.StepFrame(in interrupt);
            AssertEqual(ToolStepOutcome.None, colorRes.Outcome, "Freehand.ColorModalNoComplete");
            AssertTrue(colorRes.ShouldResetHighlights, "Freehand.ColorModalResetsHighlights");
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft, "Freehand.ColorModalClearsStroke");
            AssertTrue(!MarqueePointerLogic.CanCycleSelectionMode(true, true, false, true, false, false), "Mode.BlockedDuringColorModal");

            // 3e. Freehand drawing + Cycle/Switch mode -> SetMode cancels active stroke while keeping new mode clean
            StartActiveFreehandStroke();
            AssertTrue(!MarqueePointerLogic.CanCycleSelectionMode(true, true, session.IsMouseButtonActive, false, false, false), "Mode.HotkeyBlockedWhileDrawing");
            session.SetMode(MarqueeSelectionMode.Rectangle);
            AssertEqual(MarqueeSelectionMode.Rectangle, session.Mode, "Freehand.SwitchToRect");
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft && !session.IsBusy, "Freehand.SwitchModeClearsStroke");

            // 3f. Freehand drawing + Tool Switch (CancelActiveInteraction)
            StartActiveFreehandStroke();
            session.CancelActiveInteraction();
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft && !session.IsBusy, "Freehand.ToolSwitchClearsStroke");

            // 3g. Unclosed Polygon draft -> switch to Freehand -> clears Polygon draft, ready for Freehand
            session.SetMode(MarqueeSelectionMode.Polygon);
            fStep = MakeStepInput(gate, ++frame, 15.0);
            fStep.LeftPressedThisFrame = true;
            fStep.PressGroundWorldXZ = new CoordXZ(0f, 0f);
            session.StepFrame(in fStep);
            fStep = MakeStepInput(gate, ++frame, 15.5);
            fStep.LeftPressedThisFrame = true;
            fStep.PressGroundWorldXZ = new CoordXZ(10f, 0f);
            session.StepFrame(in fStep);
            AssertEqual(2, session.PolygonDraft.Count, "CrossMode.PolyDraft2BeforeSwitch");

            session.SetMode(MarqueeSelectionMode.Freehand);
            AssertEqual(MarqueeSelectionMode.Freehand, session.Mode, "CrossMode.SwitchedToFreehand");
            AssertEqual(0, session.PolygonDraft.Count, "CrossMode.PolyDraftClearedOnSwitch");

            fStep = MakeStepInput(gate, ++frame, 16.0);
            fStep.LeftPressedThisFrame = true;
            fStep.PressGroundWorldXZ = new CoordXZ(5f, 5f);
            AssertEqual(ToolStepOutcome.FreehandStrokeStarted, session.StepFrame(in fStep).Outcome, "CrossMode.FreehandStartsImmediately");

            // 3h. ActiveUndo aborts Freehand AND blocks starting new draw across all 3 modes
            var undoIn = MakeStepInput(gate, ++frame, 17.0);
            undoIn.HasActiveUndo = true;
            undoIn.LeftPressedThisFrame = true;
            ToolStepResult undoAbort = session.StepFrame(in undoIn);
            AssertTrue(undoAbort.ShouldResetHighlights, "Undo.AbortsFreehand");
            AssertTrue(!session.FreehandDrawing && !session.HasFreehandDraft, "Undo.ClearsFreehandDraft");
            AssertEqual(ToolStepOutcome.None, undoAbort.Outcome, "Undo.BlocksNewFreehand");

            session.SetMode(MarqueeSelectionMode.Polygon);
            undoIn = MakeStepInput(gate, ++frame, 17.1);
            undoIn.HasActiveUndo = true;
            undoIn.LeftPressedThisFrame = true;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in undoIn).Outcome, "Undo.BlocksPolygon");

            session.SetMode(MarqueeSelectionMode.Rectangle);
            undoIn = MakeStepInput(gate, ++frame, 17.2);
            undoIn.HasActiveUndo = true;
            undoIn.LeftPressedThisFrame = true;
            AssertEqual(ToolStepOutcome.None, session.StepFrame(in undoIn).Outcome, "Undo.BlocksRectangle");

            // 4. Scanline fill + 8m clipped grid + long-edge terrain subdivision verification
            var geom = new ShapeFillOverlayGeometry();

            // 4a. Convex 40x40 square -> integral of scanline widths ~ 1600 m^2, grid lines at 8,16,24,32
            var square40 = new System.Collections.Generic.List<CoordXZ>
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(40f, 0f),
                new CoordXZ(40f, 40f),
                new CoordXZ(0f, 40f),
            };
            ShapeOverlayBuilder.BuildFillAndGridSegments(square40, geom);
            AssertTrue(geom.FillSegments.Count >= 8, "Scanline.SquareHasBands");
            double scanArea = 0.0;
            for (int i = 0; i < geom.FillSegments.Count; i++)
            {
                SegmentXZ s = geom.FillSegments[i];
                scanArea += Math.Abs(s.B.X - s.A.X) * geom.FillBandWidth;
            }
            AssertTrue(Math.Abs(scanArea - 1600.0) < 60.0, "Scanline.SquareAreaMatches1600");
            // 40m edge split at <= 12m => 4 edges * 4 segments = 16 outline segments
            AssertEqual(16, geom.OutlineSegments.Count, "Subdivide.Square40x4Has16EdgeSegments");
            // 4 X-grid (8,16,24,32) + 4 Z-grid (8,16,24,32) = 8 grid segments
            AssertEqual(8, geom.GridSegments.Count, "Grid8m.Square40Has8Lines");

            // 4b. Concave L-shape -> no scanline or grid midpoint falls in void quadrant (25..40, 25..40)
            var concaveL = new System.Collections.Generic.List<CoordXZ>
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(40f, 0f),
                new CoordXZ(40f, 20f),
                new CoordXZ(20f, 20f),
                new CoordXZ(20f, 40f),
                new CoordXZ(0f, 40f),
            };
            MarqueeShapeXZ concaveShape = MarqueeShapeXZ.FromPolygon(concaveL, MarqueeSelectionMode.Polygon);
            ShapeOverlayBuilder.BuildFillAndGridSegments(concaveL, geom);
            AssertTrue(geom.FillSegments.Count > 0 && geom.GridSegments.Count > 0, "Scanline.ConcaveLNonEmpty");
            for (int i = 0; i < geom.FillSegments.Count; i++)
            {
                SegmentXZ s = geom.FillSegments[i];
                CoordXZ mid = new CoordXZ(0.5f * (s.A.X + s.B.X), 0.5f * (s.A.Z + s.B.Z));
                AssertTrue(concaveShape.ContainsPoint(mid), "Scanline.ConcaveMidInside_" + i);
            }
            for (int i = 0; i < geom.GridSegments.Count; i++)
            {
                SegmentXZ g = geom.GridSegments[i];
                CoordXZ mid = new CoordXZ(0.5f * (g.A.X + g.B.X), 0.5f * (g.A.Z + g.B.Z));
                AssertTrue(concaveShape.ContainsPoint(mid), "Grid8m.ConcaveMidInside_" + i);
            }

            // 4c. Self-intersecting bowtie -> Odd-Even scanline & 8m grid respect crossover void
            var bowtie = new System.Collections.Generic.List<CoordXZ>
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(40f, 40f),
                new CoordXZ(0f, 40f),
                new CoordXZ(40f, 0f),
            };
            MarqueeShapeXZ bowtieShape = MarqueeShapeXZ.FromPolygon(bowtie, MarqueeSelectionMode.Polygon);
            ShapeOverlayBuilder.BuildFillAndGridSegments(bowtie, geom);
            AssertTrue(geom.FillSegments.Count > 0 && geom.GridSegments.Count > 0, "Scanline.BowtieNonEmpty");
            for (int i = 0; i < geom.FillSegments.Count; i++)
            {
                SegmentXZ s = geom.FillSegments[i];
                CoordXZ mid = new CoordXZ(0.5f * (s.A.X + s.B.X), 0.5f * (s.A.Z + s.B.Z));
                AssertTrue(bowtieShape.ContainsPoint(mid), "Scanline.BowtieMidInside_" + i);
            }
            for (int i = 0; i < geom.GridSegments.Count; i++)
            {
                SegmentXZ g = geom.GridSegments[i];
                CoordXZ mid = new CoordXZ(0.5f * (g.A.X + g.B.X), 0.5f * (g.A.Z + g.B.Z));
                AssertTrue(bowtieShape.ContainsPoint(mid), "Grid8m.BowtieMidInside_" + i);
            }

            // 4d. Large polygon (240x240m) scales grid step smoothly (bounded <= 32 lines) and subdivides long edges
            var huge = new System.Collections.Generic.List<CoordXZ>
            {
                new CoordXZ(0f, 0f),
                new CoordXZ(240f, 0f),
                new CoordXZ(240f, 240f),
                new CoordXZ(0f, 240f),
            };
            ShapeOverlayBuilder.BuildFillAndGridSegments(huge, geom);
            AssertTrue(geom.GridSegments.Count > 0 && geom.GridSegments.Count <= 32, "Grid8m.LargeSpanAutoScaledBounded");
            AssertTrue(geom.OutlineSegments.Count >= 40, "Subdivide.Large240mEdgesSubdivided");

            // 5. Dual-tier overlay cache invalidation policy (2D XZ cached per shape; 3D Y refreshed on terrain hints / 0.5s)
            OverlayCacheRefreshDecision steady = ShapeOverlayCachePolicy.EvaluateRefresh(false, false, false, 10.2, 10.0);
            AssertTrue(!steady.Rebuild2DGeometry && !steady.Resample3DHeights, "CachePolicy.SteadySkipsBoth");

            OverlayCacheRefreshDecision sliceDirty = ShapeOverlayCachePolicy.EvaluateRefresh(false, false, true, 10.1, 10.0);
            AssertTrue(!sliceDirty.Rebuild2DGeometry && sliceDirty.Resample3DHeights, "CachePolicy.TerrainHintResamplesHeightsOnly");

            OverlayCacheRefreshDecision intervalExpired = ShapeOverlayCachePolicy.EvaluateRefresh(false, false, false, 10.5, 10.0);
            AssertTrue(!intervalExpired.Rebuild2DGeometry && intervalExpired.Resample3DHeights, "CachePolicy.IntervalResamplesHeightsOnly");

            OverlayCacheRefreshDecision heightStateFlipped = ShapeOverlayCachePolicy.EvaluateRefresh(false, true, false, 10.05, 10.0);
            AssertTrue(!heightStateFlipped.Rebuild2DGeometry && heightStateFlipped.Resample3DHeights, "CachePolicy.HeightAvailabilityFlipResamplesOnly");

            OverlayCacheRefreshDecision shapeChanged = ShapeOverlayCachePolicy.EvaluateRefresh(true, false, false, 10.05, 10.0);
            AssertTrue(shapeChanged.Rebuild2DGeometry && shapeChanged.Resample3DHeights, "CachePolicy.GeometryChangeRebuildsBoth");
        }

        private static Dictionary<string, string> ParseLocaleEntries(string sourceSection)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            var matches = System.Text.RegularExpressions.Regex.Matches(
                sourceSection,
                @"\{\s*([^,{}]+?)\s*,\s*""([^""]*)""\s*\}");
            foreach (System.Text.RegularExpressions.Match m in matches)
            {
                string keyExpr = System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim();
                dict[keyExpr] = m.Groups[2].Value;
            }
            return dict;
        }

        private static void AssertLocaleEntryValid(
            Dictionary<string, string> dict,
            string localeTag,
            string keyExpr,
            string propertyOrActionName)
        {
            AssertTrue(dict.TryGetValue(keyExpr, out string val), $"HotkeyLoc.{localeTag}.Has({keyExpr})");
            if (val != null)
            {
                AssertTrue(!string.IsNullOrWhiteSpace(val), $"HotkeyLoc.{localeTag}.NonEmpty({keyExpr})");
                AssertTrue(!string.Equals(val, propertyOrActionName, StringComparison.Ordinal),
                    $"HotkeyLoc.{localeTag}.NotRawSymbol({keyExpr})");
                AssertTrue(!val.StartsWith("OPTION[", StringComparison.OrdinalIgnoreCase)
                    && !val.StartsWith("Options.", StringComparison.OrdinalIgnoreCase),
                    $"HotkeyLoc.{localeTag}.NotRawLocaleKey({keyExpr})");
            }
        }

        private static void TestHotkeyBindingsLocalizationAndUiIcons()
        {
            string baseDir = AppContext.BaseDirectory;
            string rootDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir, "..", "..", "..", ".."));
            string settingsPath = System.IO.Path.Combine(rootDir, "Core", "Settings.cs");
            string locPath = System.IO.Path.Combine(rootDir, "Core", "Localization.cs");
            string tsxPath = System.IO.Path.Combine(rootDir, "ui", "src", "mods", "bulldoze-marquee-section.tsx");

            AssertTrue(System.IO.File.Exists(settingsPath), "HotkeyLoc.SettingsExists");
            AssertTrue(System.IO.File.Exists(locPath), "HotkeyLoc.LocalizationExists");
            AssertTrue(System.IO.File.Exists(tsxPath), "UiIcons.TsxExists");

            string settingsSrc = System.IO.File.ReadAllText(settingsPath);
            var bindingMatches = System.Text.RegularExpressions.Regex.Matches(
                settingsSrc,
                @"\[SettingsUIKeyboardBinding\(([^)]+)\)\]\s*public\s+ProxyBinding\s+(\w+)\s*\{");
            AssertEqual(27, bindingMatches.Count, "All 27 baseline deletion and filter bindings remain");

            string locSrc = ReadLocales(System.IO.Path.GetDirectoryName(locPath));
            int zhStart = locSrc.IndexOf("public sealed class LocaleZH", StringComparison.Ordinal);
            AssertTrue(zhStart > 0, "HotkeyLoc.LocaleZHFound");

            Dictionary<string, string> enDict = ParseLocaleEntries(locSrc.Substring(0, zhStart));
            Dictionary<string, string> zhDict = ParseLocaleEntries(locSrc.Substring(zhStart));

            foreach (System.Text.RegularExpressions.Match bm in bindingMatches)
            {
                string attrArgs = bm.Groups[1].Value;
                string propName = bm.Groups[2].Value;
                var actionMatch = System.Text.RegularExpressions.Regex.Match(attrArgs, @"([A-Za-z_]\w*ActionName)");
                AssertTrue(actionMatch.Success, "HotkeyLoc.ActionConstMatched(" + propName + ")");
                if (!actionMatch.Success)
                {
                    continue;
                }
                string actionConst = actionMatch.Groups[1].Value;

                string labelKey = $"m_Settings.GetOptionLabelLocaleID(nameof(Settings.{propName}))";
                string descKey = $"m_Settings.GetOptionDescLocaleID(nameof(Settings.{propName}))";
                string bindingKey = $"m_Settings.GetBindingKeyLocaleID(Settings.{actionConst})";

                AssertLocaleEntryValid(enDict, "EN", labelKey, propName);
                AssertLocaleEntryValid(enDict, "EN", descKey, propName);
                AssertLocaleEntryValid(enDict, "EN", bindingKey, actionConst);

                AssertLocaleEntryValid(zhDict, "ZH", labelKey, propName);
                AssertLocaleEntryValid(zhDict, "ZH", descKey, propName);
                AssertLocaleEntryValid(zhDict, "ZH", bindingKey, actionConst);
            }

            string tsxSrc = System.IO.File.ReadAllText(tsxPath);
            AssertTrue(!tsxSrc.Contains("coui://uil", StringComparison.OrdinalIgnoreCase), "UiIcons.NoCouiUilInTsx");
            AssertTrue(tsxSrc.Contains("BulkDelete.HotkeyToggleTool", StringComparison.Ordinal), "Hotkeys.DetailsUsesHotkeyToggleTool");
            AssertTrue(!tsxSrc.Contains("Shift+U", StringComparison.Ordinal), "Hotkeys.DetailsRemovesFakeShiftU");
            AssertTrue(System.IO.File.Exists(System.IO.Path.Combine(rootDir, "ui", "src", "mods", "confirm-icon.svg")), "UiIcons.ConfirmSvgExists");
            AssertTrue(System.IO.File.Exists(System.IO.Path.Combine(rootDir, "ui", "src", "mods", "lock-icon.svg")), "UiIcons.LockSvgExists");
            AssertTrue(System.IO.File.Exists(System.IO.Path.Combine(rootDir, "ui", "src", "mods", "star-all-icon.svg")), "UiIcons.StarAllSvgExists");
            AssertLocaleEntryValid(enDict, "EN", "\"BulkDelete.HotkeyToggleTool\"", "HotkeyToggleTool");
            AssertLocaleEntryValid(zhDict, "ZH", "\"BulkDelete.HotkeyToggleTool\"", "HotkeyToggleTool");

            string[] netSubProps = { "DeleteNetRoads", "DeleteNetTracks", "DeleteNetPipelines", "DeleteNetPowerLines", "DeleteNetOther" };
            foreach (string prop in netSubProps)
            {
                string labelKey = $"m_Settings.GetOptionLabelLocaleID(nameof(Settings.{prop}))";
                string descKey = $"m_Settings.GetOptionDescLocaleID(nameof(Settings.{prop}))";
                AssertLocaleEntryValid(enDict, "EN", labelKey, prop);
                AssertLocaleEntryValid(enDict, "EN", descKey, prop);
                AssertLocaleEntryValid(zhDict, "ZH", labelKey, prop);
                AssertLocaleEntryValid(zhDict, "ZH", descKey, prop);
            }
        }

        private static void TestBatch6aPresetsNetSubfiltersAndMatchSimilar()
        {
            // 1. Prefab-based network sub-kind classification (multi-component priority + Other fallback)
            AssertEqual(NetworkSubKind.Road,
                SelectionClassifier.ClassifyNetworkByPrefabFlags(true, false, false, false),
                "NetClassify.RoadOnly");
            AssertEqual(NetworkSubKind.Track,
                SelectionClassifier.ClassifyNetworkByPrefabFlags(false, true, false, false),
                "NetClassify.TrackOnly");
            AssertEqual(NetworkSubKind.Pipeline,
                SelectionClassifier.ClassifyNetworkByPrefabFlags(false, false, true, false),
                "NetClassify.PipelineOnly");
            AssertEqual(NetworkSubKind.PowerLine,
                SelectionClassifier.ClassifyNetworkByPrefabFlags(false, false, false, true),
                "NetClassify.PowerLineOnly");
            AssertEqual(NetworkSubKind.Road,
                SelectionClassifier.ClassifyNetworkByPrefabFlags(true, true, true, true),
                "NetClassify.MultiCompPriorityRoadOverTrackPipePower");
            AssertEqual(NetworkSubKind.Track,
                SelectionClassifier.ClassifyNetworkByPrefabFlags(false, true, true, false),
                "NetClassify.MultiCompPriorityTrackOverPipe");
            AssertEqual(NetworkSubKind.Pipeline,
                SelectionClassifier.ClassifyNetworkByPrefabFlags(false, false, true, true),
                "NetClassify.MultiCompPriorityPipeOverPower");
            AssertEqual(NetworkSubKind.Other,
                SelectionClassifier.ClassifyNetworkByPrefabFlags(false, false, false, false),
                "NetClassify.UnknownPrefabFallbackOther");

            // 2. Network mask evaluation (legacy mask without subfiltersSpecified + explicit subfilters + independent NetworkOther)
            AssertTrue(SelectionClassifier.IsNetworkMaskEnabled(SelectionFilterMask.Networks, NetworkSubKind.Road),
                "NetMask.LegacyNetworksEnablesRoad");
            AssertTrue(SelectionClassifier.IsNetworkMaskEnabled(SelectionFilterMask.Networks, NetworkSubKind.Pipeline),
                "NetMask.LegacyNetworksEnablesPipeline");
            AssertTrue(SelectionClassifier.IsNetworkMaskEnabled(SelectionFilterMask.Networks, NetworkSubKind.Other),
                "NetMask.LegacyNetworksEnablesOther");
            AssertTrue(SelectionClassifier.IsNetworkMaskEnabled(SelectionFilterMask.All, NetworkSubKind.Other),
                "NetMask.LegacyAllEnablesOther");
            AssertTrue(!SelectionClassifier.IsNetworkMaskEnabled(SelectionFilterMask.None, NetworkSubKind.Road),
                "NetMask.MasterOffDisablesAll");
            AssertTrue(!SelectionClassifier.IsNetworkMaskEnabled(SelectionFilterMask.None, NetworkSubKind.Other),
                "NetMask.MasterOffDisablesOther");

            SelectionFilterMask pipeOnlyMask =
                SelectionFilterMask.Networks | SelectionFilterMask.NetworkSubfiltersSpecified | SelectionFilterMask.NetworkPipelines;
            AssertTrue(SelectionClassifier.IsNetworkMaskEnabled(pipeOnlyMask, NetworkSubKind.Pipeline),
                "NetMask.SubfilterEnablesPipeline");
            AssertTrue(!SelectionClassifier.IsNetworkMaskEnabled(pipeOnlyMask, NetworkSubKind.Road),
                "NetMask.SubfilterBlocksRoad");
            AssertTrue(!SelectionClassifier.IsNetworkMaskEnabled(pipeOnlyMask, NetworkSubKind.Other),
                "NetMask.PartialSubfilterBlocksOther");

            // Four original sub-types on, NetworkOther off -> Other is independently excluded
            SelectionFilterMask fourOnOtherOff =
                SelectionFilterMask.Networks | SelectionFilterMask.NetworkSubfiltersSpecified |
                SelectionFilterMask.NetworkRoads | SelectionFilterMask.NetworkTracks |
                SelectionFilterMask.NetworkPipelines | SelectionFilterMask.NetworkPowerLines;
            AssertTrue(!SelectionClassifier.IsNetworkMaskEnabled(fourOnOtherOff, NetworkSubKind.Other),
                "NetMask.OtherExcludedWhenNetworkOtherUnchecked");

            // NetworkOther only -> Other enabled while Road/Track/Pipeline/PowerLine remain excluded
            SelectionFilterMask otherOnlyMask =
                SelectionFilterMask.Networks | SelectionFilterMask.NetworkSubfiltersSpecified | SelectionFilterMask.NetworkOther;
            AssertTrue(SelectionClassifier.IsNetworkMaskEnabled(otherOnlyMask, NetworkSubKind.Other),
                "NetMask.NetworkOtherEnablesOtherOnly");
            AssertTrue(!SelectionClassifier.IsNetworkMaskEnabled(otherOnlyMask, NetworkSubKind.Road),
                "NetMask.NetworkOtherOnlyExcludesRoad");

            SelectionFilterMask allNetSubMask =
                SelectionFilterMask.Networks | SelectionFilterMask.NetworkSubfiltersSpecified | SelectionFilterMask.AllNetworkSubtypes;
            AssertTrue(SelectionClassifier.IsNetworkMaskEnabled(allNetSubMask, NetworkSubKind.Other),
                "NetMask.AllSubtypesIncludesNetworkOther");

            SelectionFilterMask masterOffWithSub =
                SelectionFilterMask.NetworkSubfiltersSpecified | SelectionFilterMask.AllNetworkSubtypes;
            AssertTrue(!SelectionClassifier.IsNetworkMaskEnabled(masterOffWithSub, NetworkSubKind.Road),
                "NetMask.MasterOffOverridesSubfilters");
            AssertTrue(!SelectionClassifier.IsNetworkMaskEnabled(masterOffWithSub, NetworkSubKind.Other),
                "NetMask.MasterOffOverridesNetworkOther");

            // 3. Built-in presets & FilterPresetValues v1/v2 serialize/deserialize round-trip
            AssertTrue(FilterPresetValues.TryGetBuiltIn("greenery", out FilterPresetValues greenery, out bool greeneryUg),
                "Preset.BuiltInGreenery");
            AssertTrue(greenery.Trees && !greenery.Buildings && !greenery.Networks && greenery.NetOther && !greeneryUg,
                "Preset.GreeneryFlags");

            AssertTrue(FilterPresetValues.TryGetBuiltIn("buildings", out FilterPresetValues bld, out bool bldUg),
                "Preset.BuiltInBuildings");
            AssertTrue(bld.Buildings && bld.Residential && bld.Commercial && bld.Industrial && bld.Office && bld.NetOther && !bld.Trees && !bldUg,
                "Preset.BuildingsFlags");

            AssertTrue(FilterPresetValues.TryGetBuiltIn("surfaces", out FilterPresetValues surf, out bool surfUg),
                "Preset.BuiltInSurfaces");
            AssertTrue(surf.Areas && !surf.Decals && !surf.Buildings && surf.NetOther && !surfUg,
                "Preset.SurfacesFlags");

            AssertTrue(FilterPresetValues.TryGetBuiltIn("underground_utilities", out FilterPresetValues ugUtil, out bool ugUtilPrefers),
                "Preset.BuiltInUndergroundUtilities");
            AssertTrue(ugUtil.Networks && ugUtil.NetPipelines && ugUtil.NetPowerLines && !ugUtil.NetRoads && !ugUtil.NetTracks && !ugUtil.NetOther && ugUtilPrefers,
                "Preset.UndergroundUtilitiesFlags");
            AssertTrue(!FilterPresetValues.TryGetBuiltIn("unknown_id", out _, out _),
                "Preset.UnknownBuiltInReturnsFalse");

            // v2 round-trip: NetOther = false (underground utilities) and NetOther = true (custom all-nets)
            string serializedUg = ugUtil.Serialize();
            AssertTrue(serializedUg.StartsWith("v2:", StringComparison.Ordinal), "Preset.SerializeUsesV2");
            AssertTrue(FilterPresetValues.TryDeserialize(serializedUg, out FilterPresetValues deserializedUg),
                "Preset.DeserializeV2NetOtherFalse");
            AssertTrue(ugUtil.Equals(deserializedUg) && ugUtil.MatchesActiveMask(in deserializedUg) && !deserializedUg.NetOther,
                "Preset.RoundTripV2NetOtherFalse");

            string serializedSurf = surf.Serialize();
            AssertTrue(FilterPresetValues.TryDeserialize(serializedSurf, out FilterPresetValues deserializedSurf),
                "Preset.DeserializeV2NetOtherTrue");
            AssertTrue(surf.Equals(deserializedSurf) && surf.MatchesActiveMask(in deserializedSurf) && deserializedSurf.NetOther,
                "Preset.RoundTripV2NetOtherTrue");

            // Backward compatibility: legacy v1:<bits> without bit 15 must deserialize cleanly and default NetOther = true
            int v1Bits = (1 << 5) | (1 << 9) | (1 << 11) | (1 << 12); // Trees + Networks + NetRoads + NetTracks
            AssertTrue(FilterPresetValues.TryDeserialize("v1:" + v1Bits, out FilterPresetValues fromV1),
                "Preset.DeserializeLegacyV1Valid");
            AssertTrue(fromV1.Trees && fromV1.Networks && fromV1.NetRoads && fromV1.NetTracks && !fromV1.NetPipelines && !fromV1.NetPowerLines && fromV1.NetOther,
                "Preset.LegacyV1DefaultsNetOtherTrue");

            // v1 with 0 bits still defaults NetOther = true while preserving all other fields false
            AssertTrue(FilterPresetValues.TryDeserialize("v1:0", out FilterPresetValues fromV1Zero),
                "Preset.DeserializeLegacyV1Zero");
            AssertTrue(!fromV1Zero.Buildings && !fromV1Zero.Networks && fromV1Zero.NetOther,
                "Preset.LegacyV1ZeroDefaultsNetOtherTrue");

            AssertTrue(!FilterPresetValues.TryDeserialize("", out _), "Preset.DeserializeEmptyRejected");
            AssertTrue(!FilterPresetValues.TryDeserialize("v3:123", out _), "Preset.DeserializeBadPrefixRejected");
            AssertTrue(!FilterPresetValues.TryDeserialize("v2:-1", out _), "Preset.DeserializeNegativeRejected");
            AssertTrue(!FilterPresetValues.TryDeserialize("v1:abc", out _), "Preset.DeserializeNonIntRejected");

            // 4. Underground view link tracker (auto switch on underground_utilities + user override priority)
            var tracker = new PresetViewLinkTracker();
            bool view = false;
            view = tracker.ResolveViewForPreset(true, view);
            AssertTrue(view && tracker.HasPresetViewChange && !tracker.PreviousUnderground,
                "ViewLink.SwitchesGroundToUnderground");

            // Leaving underground preset restores previous ground view
            view = tracker.ResolveViewForPreset(false, view);
            AssertTrue(!view && !tracker.HasPresetViewChange,
                "ViewLink.RestoresGroundWhenLeavingPreset");

            // User manual toggle while on preset clears link -> leaving preset must respect user's view choice
            view = tracker.ResolveViewForPreset(true, false);
            AssertTrue(view && tracker.HasPresetViewChange, "ViewLink.AutoSwitchedAgain");
            tracker.OnUserManualViewToggle();
            view = false; // user toggled back to surface manually
            AssertTrue(!tracker.HasPresetViewChange, "ViewLink.ManualToggleClearsLink");
            view = tracker.ResolveViewForPreset(false, view);
            AssertTrue(!view, "ViewLink.RespectsUserManualSurfaceAfterPresetExit");

            // User toggled manually from ground -> preset underground -> stays underground if user manually toggled while underground
            view = tracker.ResolveViewForPreset(true, false);
            tracker.OnUserManualViewToggle();
            view = tracker.ResolveViewForPreset(false, view);
            AssertTrue(view, "ViewLink.RespectsUserManualKeepUnderground");

            // Already underground when preset applied -> does NOT record preset change
            tracker.Reset();
            view = tracker.ResolveViewForPreset(true, true);
            AssertTrue(view && !tracker.HasPresetViewChange, "ViewLink.AlreadyUndergroundNotRecordedAsPresetChange");

            // 5. Match Similar double-key filtering (PrefabId + Category)
            var candidates = new[]
            {
                new SimilarKeyCandidate { PrefabId = 0, Category = SelectionCategory.Tree },
                new SimilarKeyCandidate { PrefabId = 100, Category = SelectionCategory.Area },
                new SimilarKeyCandidate { PrefabId = 100, Category = SelectionCategory.Decal },
                new SimilarKeyCandidate { PrefabId = 0, Category = SelectionCategory.Tree },
                new SimilarKeyCandidate { PrefabId = 200, Category = SelectionCategory.Building },
            };

            List<int> zeroPrefabMatches = SelectionMatchLogic.FilterIndicesBySimilarKey(
                candidates, 0, SelectionCategory.Tree, out MatchSimilarOutcome outcomeZero);
            AssertEqual(MatchSimilarOutcome.Matched, outcomeZero, "MatchSimilar.PrefabZeroValid");
            AssertEqual(2, zeroPrefabMatches.Count, "MatchSimilar.PrefabZeroMatchCount");
            AssertTrue(zeroPrefabMatches[0] == 0 && zeroPrefabMatches[1] == 3, "MatchSimilar.PrefabZeroIndices");

            List<int> doubleKeyArea = SelectionMatchLogic.FilterIndicesBySimilarKey(
                candidates, 100, SelectionCategory.Area, out MatchSimilarOutcome outcomeArea);
            AssertEqual(MatchSimilarOutcome.Matched, doubleKeyArea.Count == 1 ? outcomeArea : MatchSimilarOutcome.None,
                "MatchSimilar.DoubleKeySeparatesAreaFromDecal");
            AssertEqual(1, doubleKeyArea[0], "MatchSimilar.DoubleKeyExactIndex");

            List<int> noMatch = SelectionMatchLogic.FilterIndicesBySimilarKey(
                candidates, 999, SelectionCategory.Building, out MatchSimilarOutcome outcomeNoMatch);
            AssertEqual(MatchSimilarOutcome.NoMatchesInSelection, outcomeNoMatch, "MatchSimilar.NoMatchOutcome");
            AssertEqual(0, noMatch.Count, "MatchSimilar.NoMatchCountZero");

            List<int> noPrefab = SelectionMatchLogic.FilterIndicesBySimilarKey(
                candidates, -1, SelectionCategory.Tree, out MatchSimilarOutcome outcomeNoPrefab);
            AssertEqual(MatchSimilarOutcome.NoPrefab, outcomeNoPrefab, "MatchSimilar.NegativePrefabRejected");

            // 6. MarqueeToolSession one-shot PickSimilarArmed across Rectangle / Polygon / Freehand & ESC/RMB cancel
            var gate = new EscapeFrameGate();
            var session = new MarqueeToolSession();
            int f = 2000;

            session.PickSimilarArmed = true;
            var clickStep = MakeStepInput(gate, ++f, 10.0);
            clickStep.HasPending = true;
            clickStep.LeftPressedThisFrame = true;
            clickStep.HasCursorWorld = false; // UI-driven or raycast pick should still emit PickSimilarAtCursor
            ToolStepResult pickRes = session.StepFrame(in clickStep);
            AssertEqual(ToolStepOutcome.PickSimilarAtCursor, pickRes.Outcome, "PickSimilar.ClickEmitsOutcomeEvenInRect");
            AssertTrue(!session.PickSimilarArmed, "PickSimilar.AutoDisarmsAfterOneShot");

            // ESC cancels PickSimilarArmed without clearing Pending
            session.PickSimilarArmed = true;
            var escStep = MakeStepInput(gate, ++f, 11.0);
            escStep.HasPending = true;
            escStep.EscapePressedThisFrame = true;
            AssertEqual(ToolStepOutcome.CancelPickSimilarWithSound, session.StepFrame(in escStep).Outcome,
                "PickSimilar.EscCancelsArmedOnly");
            AssertTrue(!session.PickSimilarArmed, "PickSimilar.EscDisarms");

            // RMB cancels PickSimilarArmed without exiting tool or clearing Pending
            session.SetMode(MarqueeSelectionMode.Polygon);
            session.PickSimilarArmed = true;
            var rmbStep = MakeStepInput(gate, ++f, 12.0);
            rmbStep.HasPending = true;
            rmbStep.RightPressedThisFrame = true;
            AssertEqual(ToolStepOutcome.CancelPickSimilarWithSound, session.StepFrame(in rmbStep).Outcome,
                "PickSimilar.RmbCancelsArmedOnlyInPolygon");
            AssertTrue(!session.PickSimilarArmed, "PickSimilar.RmbDisarms");

            // SetMode & !HasPending clear PickSimilarArmed
            session.PickSimilarArmed = true;
            session.SetMode(MarqueeSelectionMode.Freehand);
            AssertTrue(!session.PickSimilarArmed, "PickSimilar.SetModeClearsArmed");

            session.PickSimilarArmed = true;
            var noPendingStep = MakeStepInput(gate, ++f, 13.0);
            noPendingStep.HasPending = false;
            session.StepFrame(in noPendingStep);
            AssertTrue(!session.PickSimilarArmed, "PickSimilar.NoPendingClearsArmed");

            // Active polygon draft disarms / blocks PickSimilarArmed so both intents cannot coexist
            session.SetMode(MarqueeSelectionMode.Polygon);
            var polyVertexStep = MakeStepInput(gate, ++f, 14.0);
            polyVertexStep.HasPending = true;
            polyVertexStep.LeftPressedThisFrame = true;
            polyVertexStep.PressGroundWorldXZ = new CoordXZ(10f, 10f);
            session.StepFrame(in polyVertexStep);
            AssertTrue(session.HasPolygonDraft, "PickSimilar.PolyDraftActive");
            session.PickSimilarArmed = true;
            var guardStep = MakeStepInput(gate, ++f, 15.0);
            guardStep.HasPending = true;
            session.StepFrame(in guardStep);
            AssertTrue(!session.PickSimilarArmed, "PickSimilar.PolygonDraftDisarmsPickSimilar");
        }
    }
}

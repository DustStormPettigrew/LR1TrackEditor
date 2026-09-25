using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LR1TrackEditor.Scene;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LR1TrackEditor
{
    public partial class EditorWindow
    {
        private RaceInspectionResult m_raceInspection;
        private DispatcherTimer m_racePlaybackTimer;
        private bool m_updatingRaceTime;

        public void refreshRaceInspection()
        {
            RaceInspectionResult inspection = m_game?.sceneDocument == null ? null : RaceInspection.Analyze(m_game.sceneDocument);
            Dispatcher.UIThread.Post(() => SetRaceInspection(inspection));
        }

        public void ClearRaceInspection()
        {
            Dispatcher.UIThread.Post(() => SetRaceInspection(null));
        }

        private void SetRaceInspection(RaceInspectionResult inspection)
        {
            m_raceInspection = inspection;
            EnsureRacePlaybackTimer();
            m_racePlaybackTimer.Stop();
            RacePlayButton.Content = "Play";
            if (m_game != null)
            {
                m_game.raceInspection = inspection;
                m_game.selectedRaceInspectionPath = null;
                m_game.raceInspectionSample = null;
                m_game.selectedRaceInspectionIssue = null;
                m_game.raceInspectionOverlayVisible = RaceOverlayCheckBox.IsChecked == true;
            }

            RaceInspectionPanel.IsVisible = inspection != null;
            RaceInspectionEmptyLabel.IsVisible = inspection == null;
            if (inspection == null)
            {
                RacePathComboBox.ItemsSource = null;
                RaceCheckpointListBox.ItemsSource = null;
                RaceStartListBox.ItemsSource = null;
                RaceIssueListBox.ItemsSource = null;
                return;
            }

            RacePathEntry[] pathEntries = inspection.Paths.Select(path => new RacePathEntry { Path = path }).ToArray();
            RacePathComboBox.ItemsSource = pathEntries;
            RacePathComboBox.SelectedIndex = pathEntries.Length > 0 ? 0 : -1;
            RaceCheckpointListBox.ItemsSource = inspection.Checkpoints.Select(checkpoint => new RaceCheckpointEntry
            {
                Checkpoint = checkpoint,
                SequenceOrder = SequenceOrder(inspection.PrimaryCheckpointSequence, checkpoint.Index)
            }).ToArray();
            RaceStartListBox.ItemsSource = inspection.Starts.Select(start => new RaceStartEntry { Start = start }).ToArray();
            RaceIssueListBox.ItemsSource = inspection.Issues
                .OrderBy(issue => SeverityOrder(issue.Severity))
                .ThenBy(issue => issue.Code, StringComparer.OrdinalIgnoreCase)
                .Select(issue => new RaceIssueEntry { Issue = issue }).ToArray();

            int errors = inspection.Issues.Count(issue => issue.Severity == TrackIssueSeverity.Error);
            int warnings = inspection.Issues.Count(issue => issue.Severity == TrackIssueSeverity.Warning);
            int heuristics = inspection.Issues.Count(issue => issue.IsHeuristic);
            RaceInspectionSummaryLabel.Text = inspection.Checkpoints.Count + " checkpoints · " + inspection.Starts.Count +
                " starts · " + inspection.Paths.Count(path => path.Kind == RaceInspectionPathKind.RrbRoute) + " RRB routes · " +
                inspection.Paths.Count(path => path.Kind == RaceInspectionPathKind.GhbTimeTrialGhost) + " GHB ghosts · " +
                inspection.DrivingCollisionTriangleCount + " collision triangles · " + errors + " errors · " + warnings +
                " warnings (" + heuristics + " heuristic).";
            RaceScopeLabel.Text = inspection.ScopeNote;
            RaceCheckpointSequenceLabel.Text = "Primary sequence: " +
                (inspection.PrimaryCheckpointSequence.Count == 0 ? "(none)" : string.Join(" → ", inspection.PrimaryCheckpointSequence));
        }

        private static int? SequenceOrder(IReadOnlyList<int> sequence, int checkpointIndex)
        {
            for (int index = 0; index < sequence.Count; index++)
                if (sequence[index] == checkpointIndex) return index;
            return null;
        }

        private void RacePath_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RaceInspectionPath path = (RacePathComboBox.SelectedItem as RacePathEntry)?.Path;
            if (m_game != null) m_game.selectedRaceInspectionPath = path;
            m_updatingRaceTime = true;
            RaceTimeSlider.Maximum = Math.Max(0, path?.DurationMs ?? 0);
            RaceTimeSlider.Value = 0;
            m_updatingRaceTime = false;
            RacePathDetailLabel.Text = path == null ? "No route selected." :
                (path.Kind == RaceInspectionPathKind.RrbRoute ? "RRB route" : "GHB time-trial ghost") +
                " · " + path.TimingBasis + " · source: " + (string.IsNullOrWhiteSpace(path.SourcePath) ? "(unknown)" : path.SourcePath);
            UpdateRaceTime(0);
        }

        private void RaceTime_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (!m_updatingRaceTime) UpdateRaceTime((int)Math.Round(e.NewValue));
        }

        private void UpdateRaceTime(int timeMs)
        {
            RaceInspectionPath path = (RacePathComboBox.SelectedItem as RacePathEntry)?.Path;
            RaceInspectionSample sample = path?.Sample(timeMs);
            if (m_game != null) m_game.raceInspectionSample = sample;
            RaceTimeLabel.Text = sample == null ? "0.000 s" : (sample.TimeMs / 1000f).ToString("0.000") + " s";
            if (sample != null && Math.Abs(RaceTimeSlider.Value - sample.TimeMs) > 0.5)
            {
                m_updatingRaceTime = true;
                RaceTimeSlider.Value = sample.TimeMs;
                m_updatingRaceTime = false;
            }
        }

        private void RacePlay_Click(object sender, RoutedEventArgs e)
        {
            EnsureRacePlaybackTimer();
            if (m_racePlaybackTimer.IsEnabled)
            {
                m_racePlaybackTimer.Stop();
                RacePlayButton.Content = "Play";
            }
            else if (RaceTimeSlider.Maximum > 0)
            {
                if (RaceTimeSlider.Value >= RaceTimeSlider.Maximum) RaceTimeSlider.Value = 0;
                m_racePlaybackTimer.Start();
                RacePlayButton.Content = "Pause";
            }
        }

        private void EnsureRacePlaybackTimer()
        {
            if (m_racePlaybackTimer != null) return;
            m_racePlaybackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
            m_racePlaybackTimer.Tick += (_, _) =>
            {
                double next = RaceTimeSlider.Value + 32;
                if (next >= RaceTimeSlider.Maximum)
                {
                    next = RaceTimeSlider.Maximum;
                    m_racePlaybackTimer.Stop();
                    RacePlayButton.Content = "Play";
                }
                RaceTimeSlider.Value = next;
            };
        }

        private void RaceOverlay_Changed(object sender, RoutedEventArgs e)
        {
            if (m_game != null) m_game.raceInspectionOverlayVisible = RaceOverlayCheckBox.IsChecked == true;
        }

        private void RaceCheckpoint_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RaceInspectionCheckpoint checkpoint = (RaceCheckpointListBox.SelectedItem as RaceCheckpointEntry)?.Checkpoint;
            if (m_game == null || checkpoint == null) return;
            m_game.selectedViewerObject = ViewerSelectionType.Checkpoint;
            m_game.selectedCheckpointIndex = checkpoint.Index;
            m_game.selectedRaceInspectionIssue = null;
            ActivateGameSurfaceInput();
        }

        private void RaceStart_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RaceInspectionStart start = (RaceStartListBox.SelectedItem as RaceStartEntry)?.Start;
            if (m_game == null || start == null) return;
            m_game.selectedViewerObject = ViewerSelectionType.StartPosition;
            m_game.selectedStartPositionKey = start.Index;
            m_game.selectedRaceInspectionIssue = null;
            ActivateGameSurfaceInput();
        }

        private void RaceIssue_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RaceInspectionIssue issue = (RaceIssueListBox.SelectedItem as RaceIssueEntry)?.Issue;
            if (m_game == null) return;
            m_game.selectedRaceInspectionIssue = issue;
            if (issue?.CheckpointIndex is int checkpoint)
            {
                m_game.selectedViewerObject = ViewerSelectionType.Checkpoint;
                m_game.selectedCheckpointIndex = checkpoint;
            }
            else if (issue?.StartIndex is int start)
            {
                m_game.selectedViewerObject = ViewerSelectionType.StartPosition;
                m_game.selectedStartPositionKey = start;
            }
            if (!string.IsNullOrWhiteSpace(issue?.PathId))
            {
                RacePathEntry entry = (RacePathComboBox.ItemsSource as IEnumerable<RacePathEntry>)?
                    .FirstOrDefault(item => item.Path.Id == issue.PathId);
                if (entry != null)
                {
                    RacePathComboBox.SelectedItem = entry;
                    if (issue.PathPointIndex.HasValue)
                    {
                        RaceInspectionPathPoint point = entry.Path.Points.FirstOrDefault(item => item.Index == issue.PathPointIndex.Value);
                        if (point != null) RaceTimeSlider.Value = point.TimeMs;
                    }
                }
            }
            ActivateGameSurfaceInput();
        }

        private static int SeverityOrder(TrackIssueSeverity severity) => severity switch
        {
            TrackIssueSeverity.Error => 0,
            TrackIssueSeverity.Warning => 1,
            _ => 2
        };
    }
}

// ****************************************************************************
//
// Copyright (C) 2005-2026 Doom9 & al
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program; if not, write to the Free Software
// Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA  02111-1307  USA
//
// ****************************************************************************

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MeGUI.core.gui
{
    /// <summary>
    /// Track selection for BestSource (BSVideoSource / BSAudioSource) when the file has several video or audio tracks.
    /// The index itself is created by a BestSourceIndexJob (bsindex.exe).
    /// </summary>
    public sealed class BestSourceIndexWindow : Form
    {
        #region track list
        private sealed class TrackItem
        {
            public string Format;
            public string Details;
            public string Language;
            public string Info;
            public bool IsDefault;
            /// <summary>absolute stream index of the track in the file (MediaInfo StreamOrder, same numbering as BestSource), -1 if unknown</summary>
            public int TrackID = -1;
            /// <summary>number shown to the user: the track ID, or the position in the list when MediaInfo gives none</summary>
            public int Number;

            public string Summary(bool video)
            {
                string s = (video ? "Video" : "Audio") + " track #" + Number;
                if (!String.IsNullOrEmpty(Format))
                    s += " · " + Format;
                if (!String.IsNullOrEmpty(Details))
                    s += " · " + Details;
                if (!String.IsNullOrEmpty(Language))
                    s += " · " + Language;
                return s;
            }
        }

        private static string N(string s)
        {
            return s == null ? String.Empty : s.Trim();
        }

        /// <summary>
        /// Absolute stream index from the MediaInfo StreamOrder ("1" or "0-1" for some containers), -1 if not available
        /// </summary>
        private static int ParseTrackID(string streamOrder)
        {
            string so = N(streamOrder);
            int id;
            if (Int32.TryParse(so, out id) && id >= 0)
                return id;
            int dash = so.IndexOf('-');
            if (dash > 0 && Int32.TryParse(so.Substring(dash + 1), out id) && id >= 0)
                return id;
            return -1;
        }

        private static string Join(params string[] parts)
        {
            List<string> list = new List<string>();
            foreach (string p in parts)
                if (!String.IsNullOrEmpty(p))
                    list.Add(p);
            return String.Join(" · ", list.ToArray());
        }

        private static List<TrackItem> ReadTracks(string file, bool video)
        {
            List<TrackItem> list = new List<TrackItem>();
            try
            {
                using (MediaInfoWrapper.MediaInfo mi = new MediaInfoWrapper.MediaInfo(file))
                {
                    if (video)
                    {
                        if (mi.Video != null)
                        {
                            foreach (MediaInfoWrapper.VideoTrack t in mi.Video)
                            {
                                TrackItem item = new TrackItem();
                                item.Format = N(t.Format);
                                string size = (N(t.Width).Length > 0 && N(t.Height).Length > 0) ? N(t.Width) + "x" + N(t.Height) : String.Empty;
                                string fps = N(t.FrameRate).Length > 0 ? N(t.FrameRate) + " fps" : String.Empty;
                                string bits = N(t.BitDepth).Length > 0 ? N(t.BitDepth) + " bit" : String.Empty;
                                item.Details = Join(size, fps, bits);
                                item.Language = N(t.LanguageString);
                                item.TrackID = ParseTrackID(t.StreamOrder);
                                item.IsDefault = N(t.Default).Equals("Yes", StringComparison.OrdinalIgnoreCase);
                                item.Info = Join(N(t.Title), item.IsDefault ? "Default" : null,
                                    N(t.Forced).Equals("Yes", StringComparison.OrdinalIgnoreCase) ? "Forced" : null);
                                list.Add(item);
                            }
                        }
                    }
                    else if (mi.Audio != null)
                    {
                        foreach (MediaInfoWrapper.AudioTrack t in mi.Audio)
                        {
                            TrackItem item = new TrackItem();
                            item.Format = Join(N(t.Format), N(t.FormatProfile));
                            item.Details = Join(N(t.ChannelsString), N(t.SamplingRateString));
                            item.Language = N(t.LanguageString);
                            item.TrackID = ParseTrackID(t.StreamOrder);
                            item.IsDefault = N(t.Default).Equals("Yes", StringComparison.OrdinalIgnoreCase);
                            item.Info = Join(N(t.Title), item.IsDefault ? "Default" : null,
                                N(t.Forced).Equals("Yes", StringComparison.OrdinalIgnoreCase) ? "Forced" : null);
                            list.Add(item);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // no track list: BestSource uses its default track
            }
            // the track ID is only used when MediaInfo gives one for every track and they are all different
            bool ids = list.Count > 0;
            HashSet<int> seen = new HashSet<int>();
            foreach (TrackItem it in list)
                if (it.TrackID < 0 || !seen.Add(it.TrackID))
                    ids = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (!ids)
                    list[i].TrackID = -1;
                list[i].Number = ids ? list[i].TrackID : i + 1;
            }
            return list;
        }
        #endregion

        #region selected video tracks
        private static readonly Dictionary<string, int> videoTracks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private static string KeyOf(string file)
        {
            try { return Path.GetFullPath(file); }
            catch (Exception) { return file ?? String.Empty; }
        }

        /// <summary>
        /// BestSource track argument chosen for this video file during this session, -1 (first video track) if none
        /// </summary>
        public static int GetVideoTrack(string file)
        {
            if (String.IsNullOrEmpty(file))
                return -1;
            lock (videoTracks)
            {
                int track;
                return videoTracks.TryGetValue(KeyOf(file), out track) ? track : -1;
            }
        }

        public static void SetVideoTrack(string file, int track)
        {
            lock (videoTracks)
            {
                if (track == -1)
                    videoTracks.Remove(KeyOf(file));
                else
                    videoTracks[KeyOf(file)] = track;
            }
        }

        /// <summary>
        /// ", track=N" for BSVideoSource / BSAudioSource, or an empty string for the default track (-1)
        /// </summary>
        public static string TrackArgument(int track)
        {
            return track == -1 ? String.Empty : ", track=" + track;
        }
        #endregion

        #region public entry points
        /// <summary>
        /// Lets the user pick the video or audio track when the file has more than one.
        /// </summary>
        /// <param name="track">BestSource track argument: the absolute track ID (MediaInfo), or -1 (first track) / -n (nth track of this type) when MediaInfo gives no usable ID</param>
        /// <returns>false if the user cancelled</returns>
        public static bool SelectTrack(IWin32Window owner, string file, bool video, out int track)
        {
            track = -1;
            List<TrackItem> items = ReadTracks(file, video);
            if (items.Count > 1)
            {
                using (BestSourceIndexWindow w = new BestSourceIndexWindow(file, video, items))
                {
                    if (w.ShowDialog(owner) != DialogResult.OK)
                        return false;
                    TrackItem chosen = items[w.SelectedTrackIndex];
                    track = chosen.TrackID >= 0 ? chosen.TrackID : -(w.SelectedTrackIndex + 1);
                }
            }
            if (video)
                SetVideoTrack(file, track);
            return true;
        }

        #endregion

        #region form
        private Label lblFile;
        private Label lblFolder;
        private ListView lvTracks;
        private Button btnOpen;
        private Button btnCancel;

        private List<TrackItem> trackItems;

        private int SelectedTrackIndex
        {
            get { return lvTracks != null && lvTracks.SelectedIndices.Count > 0 ? lvTracks.SelectedIndices[0] : 0; }
        }

        /// <summary>track selection mode</summary>
        private BestSourceIndexWindow(string file, bool video, List<TrackItem> items)
        {
            BuildCommon(file, (video ? "Select the video track" : "Select the audio track"));

            lblFolder.Text = SafeFolder(file) + " · " + items.Count + (video ? " video tracks" : " audio tracks");

            trackItems = items;
            lvTracks = new ListView();
            lvTracks.View = View.Details;
            lvTracks.FullRowSelect = true;
            lvTracks.MultiSelect = false;
            lvTracks.HideSelection = false;
            lvTracks.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lvTracks.Location = new Point(12, 56);
            lvTracks.Size = new Size(456, 150);
            lvTracks.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            lvTracks.Columns.Add("#", 32);
            lvTracks.Columns.Add("Format", 110);
            lvTracks.Columns.Add("Details", 140);
            lvTracks.Columns.Add("Language", 70);
            lvTracks.Columns.Add("Info", 100);
            int selected = 0;
            for (int i = 0; i < items.Count; i++)
            {
                ListViewItem lvi = new ListViewItem(items[i].Number.ToString());
                lvi.SubItems.Add(items[i].Format);
                lvi.SubItems.Add(items[i].Details);
                lvi.SubItems.Add(items[i].Language);
                lvi.SubItems.Add(items[i].Info);
                lvTracks.Items.Add(lvi);
                if (items[i].IsDefault && selected == 0)
                    selected = i;
            }
            lvTracks.Items[selected].Selected = true;
            lvTracks.Items[selected].Focused = true;
            lvTracks.ItemActivate += delegate { if (lvTracks.SelectedIndices.Count > 0) { DialogResult = DialogResult.OK; Close(); } };
            lvTracks.SelectedIndexChanged += delegate { UpdateOpenButton(); };
            Controls.Add(lvTracks);

            btnOpen = new Button();
            btnOpen.Location = new Point(368, 216);
            btnOpen.Size = new Size(100, 25);
            btnOpen.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnOpen.DialogResult = DialogResult.OK;
            btnOpen.UseVisualStyleBackColor = true;
            Controls.Add(btnOpen);
            AcceptButton = btnOpen;

            btnCancel.Location = new Point(282, 216);
            CancelButton = btnCancel;

            ClientSize = new Size(480, 253);
            MinimumSize = new Size(420, 260);
            FormBorderStyle = FormBorderStyle.Sizable;
            UpdateOpenButton();
            ResumeLayout(false);
            PerformLayout();
        }

        private void BuildCommon(string file, string title)
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(6F, 13F);
            AutoScaleMode = AutoScaleMode.Font;
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            if (MainForm.Instance != null && MainForm.Instance.Icon != null)
                Icon = MainForm.Instance.Icon;

            lblFile = new Label();
            lblFile.AutoEllipsis = true;
            lblFile.Location = new Point(12, 12);
            lblFile.Size = new Size(456, 17);
            lblFile.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblFile.Font = new Font(Font, FontStyle.Bold);
            lblFile.Text = Path.GetFileName(file);
            Controls.Add(lblFile);

            lblFolder = new Label();
            lblFolder.AutoEllipsis = true;
            lblFolder.Location = new Point(12, 31);
            lblFolder.Size = new Size(456, 17);
            lblFolder.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblFolder.ForeColor = SystemColors.GrayText;
            Controls.Add(lblFolder);

            btnCancel = new Button();
            btnCancel.Text = "Cancel";
            btnCancel.Size = new Size(75, 25);
            btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.UseVisualStyleBackColor = true;
            Controls.Add(btnCancel);
        }

        private static string SafeFolder(string file)
        {
            try { return Path.GetDirectoryName(Path.GetFullPath(file)); }
            catch (Exception) { return String.Empty; }
        }

        private void UpdateOpenButton()
        {
            btnOpen.Text = "Open track #" + trackItems[SelectedTrackIndex].Number;
        }

        #endregion
    }
}

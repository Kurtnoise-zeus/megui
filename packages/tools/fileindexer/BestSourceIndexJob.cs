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

namespace MeGUI
{
    /// <summary>
    /// Creates the BestSource index (.bsindex) of one video or audio track with bsindex.exe, so that
    /// the AviSynth script opens instantly afterwards.
    /// </summary>
    public class BestSourceIndexJob : IndexJob
    {
        private bool isVideo = true;
        private int track = -1;
        private double drcScale = 0;

        public BestSourceIndexJob()
            : base()
        {
        }

        public BestSourceIndexJob(string input, bool video, int track, double drcScale, bool loadSources) : base()
        {
            Input = input;
            Output = String.Empty; // the index is written by BestSource to its own cache folder
            IsVideo = video;
            Track = track;
            DrcScale = drcScale;
            LoadSources = loadSources;
            DemuxMode = 0;
            DemuxVideo = false;
        }

        /// <summary>true for a video track, false for an audio track</summary>
        public bool IsVideo
        {
            get { return isVideo; }
            set { isVideo = value; }
        }

        /// <summary>BestSource track argument: absolute track number (>= 0), or -n for the nth track of this type</summary>
        public int Track
        {
            get { return track; }
            set { track = value; }
        }

        /// <summary>audio only: drc_scale used by the script (it is part of the index)</summary>
        public double DrcScale
        {
            get { return drcScale; }
            set { drcScale = value; }
        }

        public override string CodecString
        {
            get { return "bsindex"; }
        }

        public override string EncodingMode
        {
            get { return "idx"; }
        }
    }
}

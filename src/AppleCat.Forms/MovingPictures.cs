// AppleCat, an accessible IRC client for macOS
// Copyright (C) 2026 Jeremiah Ticket
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later
// version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
// PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with
// this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>
/// Lets pictures with several frames move, where and as long as the settings allow it. While one is
/// still, or out of sight, it is an ordinary picture and costs nothing.
/// </summary>
/// <typeparam name="T">What the system calls a picture.</typeparam>
/// <param name="read">The first picture of a file in its full size, four bytes for each point: blue, green, red and alpha. Null when it can't be read.</param>
/// <param name="make">Makes a picture of such points, with a width and a height.</param>
/// <param name="later">Does something once after a time, on the same thread.</param>
/// <param name="isStill">The system is set to show no animations.</param>
public sealed class MovingPictures<T>(Func<byte[], (byte[] Pixels, int Width, int Height)?> read, Func<byte[], int, int, T> make, Action<TimeSpan, Action> later, Func<bool> isStill)
    where T : class
{
    private readonly ConditionalWeakTable<byte[], StrongBox<Player?>> _known = [];

    /// <summary>When the user wants them to move.</summary>
    public Motion Choice { get; set; }

    /// <summary>Whether anything may move at all.</summary>
    public bool IsOn => Choice != Motion.Never && !isStill();

    /// <summary>What makes a picture on the screen move when it is time to. Null when it has only one frame, or nothing may move.</summary>
    /// <param name="show">Shows another picture in its place, or for null the one that was there at first.</param>
    /// <param name="hasSwitch">A switch beside it decides, and not the time.</param>
    public Viewer? Let(ReadOnlyMemory<byte> file, Action<T?> show, bool hasSwitch = false) =>
        IsOn && MemoryMarshal.TryGetArray(file, out var held) && held is { Array: { } array, Offset: 0 } && held.Count == array.Length
            && _known.GetValue(array, a => new(MovingPicture.Read(a) is { } picture ? new Player(this, a, picture) : null)).Value is { } player
            ? new(this, player, show, hasSwitch) : null;

    /// <summary>One place on the screen that shows a picture. It moves nothing until it is said to be in sight.</summary>
    public sealed class Viewer
    {
        private readonly MovingPictures<T> _all;
        private readonly Player _player;
        private readonly Action<T?> _show;
        private readonly bool _hasSwitch;
        private TimeSpan _sinceSelected;

        internal Viewer(MovingPictures<T> all, Player player, Action<T?> show, bool hasSwitch) => (_all, _player, _show, _hasSwitch) = (all, player, show, hasSwitch);

        /// <summary>It moves now.</summary>
        public bool IsMoving { get; private set; }

        /// <summary>It is on the screen.</summary>
        public bool IsSeen
        {
            get;
            set => Set(ref field, value);
        }

        /// <summary>The mouse is over it.</summary>
        public bool IsPointedAt
        {
            get;
            set => Set(ref field, value);
        }

        /// <summary>The message that it is in is selected.</summary>
        public bool IsSelected
        {
            get;
            set
            {
                _sinceSelected = value == field ? _sinceSelected : default;
                Set(ref field, value);
            }
        }

        /// <summary>The switch beside it is on.</summary>
        public bool IsSwitchedOn
        {
            get;
            set => Set(ref field, value);
        }

        internal void Show(T picture) => _show(picture);

        /// <summary>Time has passed while it moved.</summary>
        internal void Pass(TimeSpan time)
        {
            _sinceSelected += IsSelected ? time : default;
            Check();
        }

        private void Set(ref bool field, bool value)
        {
            if (field != value)
            {
                field = value;
                Check();
            }
        }

        /// <summary>Starts or stops it, as things are now.</summary>
        internal void Check()
        {
            var (choice, still) = (_all.Choice, _all.IsStill);
            var isWanted = IsSeen && !_player.IsBroken
                && (_hasSwitch ? MovingPicture.Moves(choice, still, IsSwitchedOn || (IsPointedAt && choice == Motion.Hover), false, MovingPicture.Longest)
                    : MovingPicture.Moves(choice, still, IsPointedAt, false, _player.Shown)
                        || MovingPicture.Moves(choice == Motion.Never ? choice : Motion.Hover, still, false, IsSelected, _sinceSelected));
            if (isWanted == IsMoving)
            {
                return;
            }

            IsMoving = isWanted;
            if (isWanted)
            {
                _player.Add(this);
            }
            else
            {
                _player.Remove(this);
                _show(null);
            }
        }
    }

    private bool IsStill => isStill();

    /// <summary>The frames of one file. Everything that shows it at the same time shows the same one.</summary>
    internal sealed class Player(MovingPictures<T> all, byte[] file, MovingPicture picture)
    {
        private readonly List<Viewer> _viewers = [];
        private MovingCanvas? _canvas;
        private T? _now;

        /// <summary>Which start this is. What waits for a frame of an earlier one does nothing.</summary>
        private int _run;

        /// <summary>For how long it moved by itself. It doesn't begin again when its row is drawn again.</summary>
        public TimeSpan Shown { get; private set; }

        /// <summary>The system couldn't read one of its frames.</summary>
        public bool IsBroken { get; private set; }

        public void Add(Viewer viewer)
        {
            _viewers.Add(viewer);
            if (_now is { } now)
            {
                viewer.Show(now);
                return;
            }

            _canvas = new(picture);
            Draw(++_run);
        }

        public void Remove(Viewer viewer)
        {
            _viewers.Remove(viewer);
            if (_viewers.Count == 0)
            {
                _run++;
                (_canvas, _now) = (null, null);
            }
        }

        private void Draw(int run)
        {
            if (_canvas is not { } canvas)
            {
                return;
            }

            var number = canvas.Next;
            if (Read(number) is not { } frame)
            {
                IsBroken = true;
                foreach (var viewer in _viewers.ToList())
                {
                    viewer.Check();
                }

                return;
            }

            var time = canvas.Draw(frame);
            _now = all.Make(canvas.Pixels.ToArray(), picture.Width, picture.Height);
            foreach (var viewer in _viewers.ToList())
            {
                viewer.Show(_now);
            }

            all.Later(time, () =>
            {
                if (run != _run)
                {
                    return;
                }

                Shown += time;
                foreach (var viewer in _viewers.ToList())
                {
                    viewer.Pass(time);
                }

                if (run == _run)
                {
                    Draw(run);
                }
            });
        }

        /// <summary>The points of one frame. Some systems give it as large as it is, and others in its place in the whole picture.</summary>
        private byte[]? Read(int number)
        {
            var place = picture.Frames[number];
            if (all.ReadFile(picture.FileOf(file, number)) is not var (pixels, width, height) || pixels.Length != width * height * 4)
            {
                return null;
            }

            if ((width, height) == (place.Width, place.Height))
            {
                return pixels;
            }

            if ((width, height) != (picture.Width, picture.Height))
            {
                return null;
            }

            var its = new byte[place.Width * place.Height * 4];
            for (var y = 0; y < place.Height; y++)
            {
                pixels.AsSpan((((place.Top + y) * width) + place.Left) * 4, place.Width * 4).CopyTo(its.AsSpan(y * place.Width * 4));
            }

            return its;
        }
    }

    private T Make(byte[] pixels, int width, int height) => make(pixels, width, height);

    private void Later(TimeSpan time, Action action) => later(time, action);

    private (byte[] Pixels, int Width, int Height)? ReadFile(byte[] file) => read(file);
}

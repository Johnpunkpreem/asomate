using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Asomate
{
    /// <summary>
    /// Video en vivo sin bordes, encima de las demas ventanas y sin quitarles el foco.
    /// Con varias camaras se divide en cuadros. Se oculta solo. Un clic lo cierra; arrastrarlo lo mueve,
    /// sus bordes cambian el tamano y un boton lo extiende a toda la pantalla.
    /// </summary>
    sealed class VideoForm : Form
    {
        /// <summary>El boton de pantalla completa se ve al abrir, y despues solo con el mouse encima.</summary>
        const long ButtonMs = 4000;
        public const int MaxTiles = 4;
        const int Gap = 12;
        // Marco de los bordes para cambiar el tamano con el mouse.
        const int Grip = 6;
        // Lo minimo que debe quedar a la vista para reusar el lugar guardado.
        const int MinVisible = 120;

        readonly Panel grid = new Panel();
        readonly ExpandButton expand = new ExpandButton();
        /// <summary>Las camaras a la vista, en el orden en que llegaron.</summary>
        readonly List<VideoTile> tiles = new List<VideoTile>();
        /// <summary>Cuadros ya creados que ahora no se usan.</summary>
        readonly Stack<VideoTile> spare = new Stack<VideoTile>();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        long shownAt;
        bool fullScreen;
        /// <summary>Se uso el boton: hasta que se cierre no manda la posicion de los ajustes.</summary>
        bool fullChosen;
        /// <summary>Lugar al que se vuelve desde la pantalla completa; vacio si se abrio asi.</summary>
        Rectangle before;
        bool pressed;
        bool dragging;
        Point pressAt;
        Point startLocation;

        public Settings Settings { get; private set; }

        /// <summary>La otra ventana de video.</summary>
        public VideoForm Other;
        /// <summary>La que se abre cuando la primera esta llena; tiene su propio lugar guardado.</summary>
        public bool IsSecond;

        /// <summary>El usuario dejo el video en otro lugar o con otro tamano.</summary>
        public event Action<Rectangle> BoundsChosen;

        public VideoForm()
        {
            Text = Texts.Get("app_name");
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(320, 180);
            // Un marco fino gris: deja ver que se puede tomar por el borde.
            BackColor = Color.FromArgb(0x40, 0x40, 0x40);

            grid.Dock = DockStyle.Fill;
            grid.BackColor = BackColor;
            grid.Resize += delegate { Arrange(); };
            Controls.Add(grid);

            expand.Visible = false;
            expand.Click += delegate { ToggleFull(); };
            Controls.Add(expand);
            expand.BringToFront();

            timer.Interval = 250;
            timer.Tick += delegate { Tick(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                const int NoActivate = 0x08000000, ToolWindow = 0x80, Topmost = 0x8;
                CreateParams p = base.CreateParams;
                p.ExStyle |= NoActivate | ToolWindow | Topmost;
                return p;
            }
        }

        /// <summary>Llego un aviso: la camara se suma a las que se ven o, si ya esta, se alarga su tiempo.</summary>
        public void ShowAlert(Camera alert)
        {
            Add(alert);
            Present();
        }

        /// <summary>La pidio el usuario: se ve solo esa.</summary>
        public void ShowCamera(Camera wanted)
        {
            foreach (VideoTile tile in tiles.ToArray()) if (tile.Camera.Id != wanted.Id) Remove(tile);
            Add(wanted);
            Present();
        }

        public bool IsFull { get { return tiles.Count >= MaxTiles; } }

        /// <summary>Cuando se cumple el tiempo de la primera que se ira.</summary>
        public long NextDeadline { get { return tiles.Min(t => t.Deadline); } }

        public bool Shows(int id)
        {
            return tiles.Exists(t => t.Camera.Id == id);
        }

        /// <summary>Quita la que iba a cerrarse antes, para hacer lugar a otra.</summary>
        public void RemoveNext()
        {
            Remove(tiles.OrderBy(t => t.Deadline).First());
        }

        public void KeepOnly(Camera[] cameras)
        {
            foreach (VideoTile tile in tiles.ToArray()) if (!cameras.Any(c => c.Id == tile.Camera.Id)) Remove(tile);
            if (tiles.Count == 0) HideVideo();
            else Arrange();
        }

        void Add(Camera camera)
        {
            VideoTile tile = tiles.Find(t => t.Camera.Id == camera.Id);
            if (tile != null)
            {
                tile.Again();
            }
            else
            {
                tile = spare.Count > 0 ? spare.Pop() : NewTile();
                tiles.Add(tile);
                tile.Open(camera);
                if (tiles.Count > 1) Log.Write("Video: se suma la camara " + camera.Id + ", " + tiles.Count + " a la vez");
            }
            tile.Deadline = Detector.Now + Settings.Seconds * 1000L;
        }

        VideoTile NewTile()
        {
            VideoTile tile = new VideoTile();
            foreach (Control c in tile.Handles)
            {
                c.MouseDown += OnPress;
                c.MouseMove += OnDrag;
                c.MouseUp += OnRelease;
                c.Cursor = Cursors.SizeAll;
            }
            grid.Controls.Add(tile);
            return tile;
        }

        void Remove(VideoTile tile)
        {
            tiles.Remove(tile);
            tile.CloseVideo();
            spare.Push(tile);
        }

        void Present()
        {
            Arrange();
            Power.KeepDisplayOn(true);
            if (Visible) return;
            shownAt = Detector.Now;
            Place();
            Show();
            Power.WakeDisplay();
            timer.Start();
            ShowButton();
        }

        /// <summary>Entre todas llenan la ventana, que no cambia de tamano.</summary>
        void Arrange()
        {
            if (tiles.Count == 0) return;
            Rectangle[] cells = Grid.Cells(grid.ClientSize.Width, grid.ClientSize.Height, tiles.Count);
            for (int i = 0; i < cells.Length; i++)
            {
                tiles[i].Bounds = cells[i];
                tiles[i].ShowTitle(cells.Length > 1);
            }
        }

        /// <summary>Ajustes nuevos. Las camaras eliminadas dejan de verse.</summary>
        public void Use(Settings settings)
        {
            Settings = settings;
            if (tiles.Count == 0) return;
            foreach (VideoTile tile in tiles.ToArray())
            {
                Camera camera = settings.Find(tile.Camera.Id);
                if (camera == null) Remove(tile);
                else tile.Use(camera);
            }
            if (tiles.Count == 0) HideVideo();
            else Arrange();
        }

        /// <summary>Cambiaron los ajustes de posicion: si se esta viendo, se mueve ya.</summary>
        public void Replace()
        {
            if (Visible && !dragging && !fullChosen) Place();
        }

        public void HideVideo()
        {
            if (!Visible) return;
            timer.Stop();
            foreach (VideoTile tile in tiles.ToArray()) Remove(tile);
            expand.Visible = false;
            fullChosen = false;
            before = Rectangle.Empty;
            pressed = false;
            dragging = false;
            Hide();
            Power.KeepDisplayOn(Other.Visible);
        }

        void Place()
        {
            Screen screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == Settings.Monitor)
                ?? Screen.PrimaryScreen;
            if (IsSecond)
            {
                PlaceSecond(screen);
                return;
            }
            Rectangle work = screen.WorkingArea;
            string position = Settings.Position;
            if (position == "full" && !fullChosen)
            {
                Fill(screen);
                return;
            }
            SetFull(false);
            // Se abrio en pantalla completa y se redujo con el boton.
            if (position == "full") position = "center";
            if (position == "saved")
            {
                Rectangle saved;
                if (TryParse(Settings.SavedBounds, out saved) && IsVisibleSomewhere(saved))
                {
                    Bounds = saved;
                    return;
                }
                // El lugar guardado ya no se ve (por ejemplo, se quito un monitor).
                work = Screen.PrimaryScreen.WorkingArea;
                position = "br";
            }
            int width = Math.Max(MinimumSize.Width, work.Width * 2 / 5);
            int height = width * 9 / 16;
            int left = position == "bl" || position == "tl" ? work.Left + Gap
                : position == "center" ? work.Left + (work.Width - width) / 2
                : work.Right - width - Gap;
            int top = position == "tl" || position == "tr" ? work.Top + Gap
                : position == "center" ? work.Top + (work.Height - height) / 2
                : work.Bottom - height - Gap;
            Bounds = new Rectangle(left, top, width, height);
        }

        /// <summary>Donde la dejo el usuario o, si no, en la esquina de enfrente de la primera.</summary>
        void PlaceSecond(Screen screen)
        {
            Rectangle bounds;
            if (Settings.Position == "full" && !fullChosen)
            {
                Screen free = Screen.AllScreens.FirstOrDefault(s => s.DeviceName != screen.DeviceName);
                if (free != null)
                {
                    Fill(free);
                    return;
                }
            }
            SetFull(false);
            if (TryParse(Settings.SecondBounds, out bounds) && IsVisibleSomewhere(bounds))
            {
                Bounds = bounds;
                return;
            }
            Rectangle taken = Other.NormalBounds;
            Rectangle work = Screen.FromRectangle(taken).WorkingArea;
            int width = Math.Min(taken.Width, work.Width / 2 - Gap), height = Math.Min(taken.Height, work.Height / 2 - Gap);
            if (taken.Width >= work.Width) { width = Math.Max(MinimumSize.Width, work.Width * 2 / 5); height = width * 9 / 16; }
            int left = work.Left + Gap, right = work.Right - width - Gap, top = work.Top + Gap, bottom = work.Bottom - height - Gap;
            bool onRight = taken.Left + taken.Width / 2 >= work.Left + work.Width / 2;
            bool below = taken.Top + taken.Height / 2 >= work.Top + work.Height / 2;
            // La de enfrente a la misma altura; si se encima, la que menos tape.
            Bounds = new[] { new Point(onRight ? left : right, below ? bottom : top), new Point(onRight ? left : right, below ? top : bottom),
                    new Point(onRight ? right : left, below ? top : bottom), new Point(onRight ? right : left, below ? bottom : top) }
                .Select(p => new Rectangle(p, new Size(width, height)))
                .OrderBy(r => { Rectangle o = Rectangle.Intersect(r, taken); return (long)o.Width * o.Height; }).First();
        }

        /// <summary>Su lugar sin contar la pantalla completa del boton.</summary>
        Rectangle NormalBounds { get { return fullScreen && !before.IsEmpty ? before : Bounds; } }

        void Fill(Screen screen)
        {
            SetFull(true);
            Bounds = screen.Bounds;
        }

        void SetFull(bool full)
        {
            fullScreen = full;
            Padding = full ? Padding.Empty : new Padding(Grip);
        }

        /// <summary>Se extiende a toda la pantalla en la que esta, o vuelve al tamano de antes.</summary>
        void ToggleFull()
        {
            fullChosen = true;
            if (!fullScreen)
            {
                before = Bounds;
                Fill(Screen.FromRectangle(Bounds));
            }
            else if (before.IsEmpty)
            {
                Place();
            }
            else
            {
                SetFull(false);
                Bounds = before;
            }
            ShowButton();
        }

        void ShowButton()
        {
            int edge = fullScreen ? 0 : Grip;
            expand.Location = new Point(ClientSize.Width - expand.Width - edge, edge);
            expand.SetExpanded(fullScreen);
            expand.Visible = Detector.Now - shownAt < ButtonMs || Bounds.Contains(Cursor.Position);
        }

        static bool IsVisibleSomewhere(Rectangle r)
        {
            foreach (Screen s in Screen.AllScreens)
            {
                Rectangle seen = Rectangle.Intersect(s.WorkingArea, r);
                if (seen.Width >= MinVisible && seen.Height >= MinVisible) return true;
            }
            return false;
        }

        public static string Format(Rectangle r)
        {
            return string.Join(",", new[] { r.X, r.Y, r.Width, r.Height }
                .Select(n => n.ToString(CultureInfo.InvariantCulture)));
        }

        static bool TryParse(string text, out Rectangle r)
        {
            r = Rectangle.Empty;
            string[] parts = (text ?? "").Split(',');
            if (parts.Length != 4) return false;
            int[] n = new int[4];
            for (int i = 0; i < 4; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return false;
            }
            if (n[2] < 100 || n[3] < 60) return false;
            r = new Rectangle(n[0], n[1], n[2], n[3]);
            return true;
        }

        // Un clic sin mover cierra; mantener y arrastrar mueve.
        void OnPress(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            dragging = false;
            pressAt = ((Control)sender).PointToScreen(e.Location);
            startLocation = Location;
        }

        void OnDrag(object sender, MouseEventArgs e)
        {
            if (!pressed || fullScreen) return;
            Point now = ((Control)sender).PointToScreen(e.Location);
            int dx = now.X - pressAt.X;
            int dy = now.Y - pressAt.Y;
            if (!dragging)
            {
                Size slack = SystemInformation.DragSize;
                if (Math.Abs(dx) < slack.Width && Math.Abs(dy) < slack.Height) return;
                dragging = true;
            }
            Location = new Point(startLocation.X + dx, startLocation.Y + dy);
        }

        void OnRelease(object sender, MouseEventArgs e)
        {
            if (!pressed || e.Button != MouseButtons.Left) return;
            pressed = false;
            if (dragging)
            {
                dragging = false;
                Remember();
            }
            else
            {
                HideVideo();
            }
        }

        /// <summary>Termino de cambiar el tamano desde un borde.</summary>
        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (Visible && !fullScreen) Remember();
        }

        void Remember()
        {
            Action<Rectangle> handler = BoundsChosen;
            if (handler != null) handler(Bounds);
        }

        /// <summary>Los bordes se comportan como los de una ventana normal.</summary>
        protected override void WndProc(ref Message m)
        {
            const int NcHitTest = 0x84;
            base.WndProc(ref m);
            if (m.Msg != NcHitTest || fullScreen) return;
            Point p = PointToClient(new Point(unchecked((short)(long)m.LParam),
                unchecked((short)((long)m.LParam >> 16))));
            bool left = p.X < Grip, right = p.X >= ClientSize.Width - Grip;
            bool top = p.Y < Grip, bottom = p.Y >= ClientSize.Height - Grip;
            int hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17
                : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 0;
            if (hit != 0) m.Result = (IntPtr)hit;
        }

        void Tick()
        {
            long now = Detector.Now;
            if (!pressed)
            {
                VideoTile[] over = tiles.Where(t => now >= t.Deadline).ToArray();
                if (over.Length == tiles.Count)
                {
                    Log.Write("Tiempo cumplido");
                    HideVideo();
                    return;
                }
                foreach (VideoTile tile in over) Remove(tile);
                // Las que siguen ocupan el lugar que quedo libre.
                if (over.Length > 0) Arrange();
            }
            foreach (VideoTile tile in tiles) tile.Tick(now);
            ShowButton();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}

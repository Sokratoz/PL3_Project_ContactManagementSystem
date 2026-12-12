namespace ContactManager

open System
open System.Collections.Generic
open System.Drawing
open System.Drawing.Drawing2D
open System.Drawing.Imaging
open System.Drawing.Text
open System.IO
open System.Net.Http
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open System.Windows.Forms
open ContactManager.ContactService
open ContactManager.Persistence

module Program =
    let private navy = Color.FromArgb(18, 17, 38)
    let private card = Color.FromArgb(185, 24, 22, 50)
    let private cardLight = Color.FromArgb(160, 32, 26, 60)
    let private muted = Color.FromArgb(186, 182, 214)
    let private defaultPurple = Color.FromArgb(124, 77, 255)
    let private http = new HttpClient()
    do http.Timeout <- TimeSpan.FromSeconds(5.0)

    let private avatarPalette =
        [|
            Color.FromArgb(76, 141, 255)
            Color.FromArgb(124, 77, 255)
            Color.FromArgb(37, 184, 123)
            Color.FromArgb(242, 153, 74)
            Color.FromArgb(235, 87, 131)
            Color.FromArgb(43, 181, 208)
        |]

    let private parseColorHex (hex: string) fallback =
        try
            if String.IsNullOrWhiteSpace hex then
                fallback
            else
                ColorTranslator.FromHtml(hex.Trim())
        with _ ->
            fallback

    let private lerp (a: float32) (b: float32) (t: float32) = a + (b - a) * t

    let private blendColor (c1: Color) (c2: Color) (t: float32) =
        let cl = max 0.0f (min 1.0f t)
        let r = int (lerp (float32 c1.R) (float32 c2.R) cl)
        let g = int (lerp (float32 c1.G) (float32 c2.G) cl)
        let b = int (lerp (float32 c1.B) (float32 c2.B) cl)
        let a = int (lerp (float32 c1.A) (float32 c2.A) cl)
        Color.FromArgb(a, r, g, b)

    let private roundedPath (r: Rectangle) radius =
        let p = new GraphicsPath()
        let w = max 2 r.Width
        let h = max 2 r.Height
        let rad = max 1 (min radius (min (w / 2) (h / 2)))
        let d = rad * 2
        p.AddArc(r.X, r.Y, d, d, 180.0f, 90.0f)
        p.AddArc(r.X + w - d, r.Y, d, d, 270.0f, 90.0f)
        p.AddArc(r.X + w - d, r.Y + h - d, d, d, 0.0f, 90.0f)
        p.AddArc(r.X, r.Y + h - d, d, d, 90.0f, 90.0f)
        p.CloseFigure()
        p

    let private drawGlassCard (g: Graphics) (rect: Rectangle) radius (theme: Theme) =
        if rect.Width > 4 && rect.Height > 4 then
            use path = roundedPath rect radius

            let fill =
                match theme with
                | Light -> Color.FromArgb(112, 132, 112, 205)
                | Dark -> Color.FromArgb(178, 21, 19, 44)
                | Sunset -> Color.FromArgb(148, 30, 22, 54)

            use br = new SolidBrush(fill)
            g.FillPath(br, path)
            use borderPen = new Pen(Color.FromArgb(46, 255, 255, 255), 1.0f)
            g.DrawPath(borderPen, path)

    type private IconKind =
        | People
        | Plus
        | Chart
        | Gear
        | Search
        | Edit
        | Trash
        | Refresh
        | User
        | Phone
        | Mail
        | Pin
        | SunCloud
        | ClearSky
        | Rain
        | Info
        | CalendarIcon
        | SunIcon
        | MoonIcon
        | Sparkle
        | DownloadIcon
        | UploadIcon
        | ClockIcon

    let private drawIcon (g: Graphics) (kind: IconKind) (r: RectangleF) (color: Color) =
        use pen =
            new Pen(color, 1.7f, LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round)

        use br = new SolidBrush(color)
        let x, y, w, h = r.X, r.Y, r.Width, r.Height

        match kind with
        | People ->
            g.FillEllipse(br, x + w * 0.28f, y + h * 0.14f, w * 0.30f, h * 0.30f)
            g.FillPie(br, x + w * 0.12f, y + h * 0.50f, w * 0.62f, h * 0.56f, 180.0f, 180.0f)
            g.FillEllipse(br, x + w * 0.58f, y + h * 0.22f, w * 0.22f, h * 0.22f)
            g.FillPie(br, x + w * 0.50f, y + h * 0.54f, w * 0.40f, h * 0.44f, 200.0f, 160.0f)
        | User ->
            g.FillEllipse(br, x + w * 0.30f, y + h * 0.12f, w * 0.40f, h * 0.40f)
            g.FillPie(br, x + w * 0.14f, y + h * 0.54f, w * 0.72f, h * 0.60f, 180.0f, 180.0f)
        | Plus ->
            g.DrawLine(pen, x + w * 0.5f, y + h * 0.18f, x + w * 0.5f, y + h * 0.82f)
            g.DrawLine(pen, x + w * 0.18f, y + h * 0.5f, x + w * 0.82f, y + h * 0.5f)
        | Chart ->
            g.FillRectangle(br, x + w * 0.14f, y + h * 0.52f, w * 0.18f, h * 0.34f)
            g.FillRectangle(br, x + w * 0.42f, y + h * 0.24f, w * 0.18f, h * 0.62f)
            g.FillRectangle(br, x + w * 0.70f, y + h * 0.38f, w * 0.18f, h * 0.48f)
        | Gear ->
            g.DrawEllipse(pen, x + w * 0.26f, y + h * 0.26f, w * 0.48f, h * 0.48f)

            for i in 0..7 do
                let ang = float i * Math.PI / 4.0
                let cx, cy = x + w * 0.5f, y + h * 0.5f
                let x1 = cx + float32 (Math.Cos ang) * w * 0.30f
                let y1 = cy + float32 (Math.Sin ang) * h * 0.30f
                let x2 = cx + float32 (Math.Cos ang) * w * 0.44f
                let y2 = cy + float32 (Math.Sin ang) * h * 0.44f
                g.DrawLine(pen, x1, y1, x2, y2)
        | Search ->
            g.DrawEllipse(pen, x + w * 0.14f, y + h * 0.14f, w * 0.54f, h * 0.54f)
            g.DrawLine(pen, x + w * 0.60f, y + h * 0.60f, x + w * 0.86f, y + h * 0.86f)
        | Edit ->
            g.DrawLine(pen, x + w * 0.20f, y + h * 0.80f, x + w * 0.74f, y + h * 0.26f)
            g.DrawLine(pen, x + w * 0.64f, y + h * 0.16f, x + w * 0.84f, y + h * 0.36f)
            g.DrawLine(pen, x + w * 0.16f, y + h * 0.84f, x + w * 0.34f, y + h * 0.80f)
        | Trash ->
            g.DrawLine(pen, x + w * 0.18f, y + h * 0.26f, x + w * 0.82f, y + h * 0.26f)
            g.DrawLine(pen, x + w * 0.36f, y + h * 0.16f, x + w * 0.64f, y + h * 0.16f)
            g.DrawRectangle(pen, x + w * 0.26f, y + h * 0.28f, w * 0.48f, h * 0.56f)
            g.DrawLine(pen, x + w * 0.42f, y + h * 0.40f, x + w * 0.42f, y + h * 0.72f)
            g.DrawLine(pen, x + w * 0.58f, y + h * 0.40f, x + w * 0.58f, y + h * 0.72f)
        | Refresh ->
            g.DrawArc(pen, x + w * 0.16f, y + h * 0.16f, w * 0.68f, h * 0.68f, 35.0f, 290.0f)
            g.DrawLine(pen, x + w * 0.66f, y + h * 0.18f, x + w * 0.84f, y + h * 0.24f)
            g.DrawLine(pen, x + w * 0.80f, y + h * 0.06f, x + w * 0.84f, y + h * 0.24f)
        | Phone ->
            let pts =
                [|
                    PointF(x + w * 0.24f, y + h * 0.20f)
                    PointF(x + w * 0.38f, y + h * 0.20f)
                    PointF(x + w * 0.44f, y + h * 0.38f)
                    PointF(x + w * 0.34f, y + h * 0.48f)
                    PointF(x + w * 0.52f, y + h * 0.66f)
                    PointF(x + w * 0.62f, y + h * 0.56f)
                    PointF(x + w * 0.80f, y + h * 0.62f)
                    PointF(x + w * 0.80f, y + h * 0.78f)
                    PointF(x + w * 0.62f, y + h * 0.82f)
                    PointF(x + w * 0.18f, y + h * 0.38f)
                |]

            g.DrawPolygon(pen, pts)
        | Mail ->
            g.DrawRectangle(pen, x + w * 0.12f, y + h * 0.22f, w * 0.76f, h * 0.56f)
            g.DrawLine(pen, x + w * 0.14f, y + h * 0.24f, x + w * 0.50f, y + h * 0.54f)
            g.DrawLine(pen, x + w * 0.86f, y + h * 0.24f, x + w * 0.50f, y + h * 0.54f)
        | Pin ->
            g.DrawEllipse(pen, x + w * 0.30f, y + h * 0.14f, w * 0.40f, h * 0.40f)
            g.DrawLine(pen, x + w * 0.34f, y + h * 0.48f, x + w * 0.50f, y + h * 0.86f)
            g.DrawLine(pen, x + w * 0.66f, y + h * 0.48f, x + w * 0.50f, y + h * 0.86f)
        | ClearSky ->
            use sunBr = new SolidBrush(Color.FromArgb(255, 200, 64))
            g.FillEllipse(sunBr, x + w * 0.22f, y + h * 0.22f, w * 0.56f, h * 0.56f)
        | SunCloud ->
            use sunBr = new SolidBrush(Color.FromArgb(255, 198, 66))
            g.FillEllipse(sunBr, x + w * 0.16f, y + h * 0.16f, w * 0.46f, h * 0.46f)
            use cloudBr = new SolidBrush(Color.FromArgb(240, 236, 240, 250))
            g.FillEllipse(cloudBr, x + w * 0.28f, y + h * 0.42f, w * 0.38f, h * 0.34f)
            g.FillEllipse(cloudBr, x + w * 0.48f, y + h * 0.48f, w * 0.36f, h * 0.28f)
            g.FillRectangle(cloudBr, x + w * 0.34f, y + h * 0.58f, w * 0.42f, h * 0.18f)
        | Rain ->
            use cloudBr = new SolidBrush(Color.FromArgb(220, 210, 222, 245))
            g.FillEllipse(cloudBr, x + w * 0.20f, y + h * 0.22f, w * 0.40f, h * 0.32f)
            g.FillEllipse(cloudBr, x + w * 0.44f, y + h * 0.28f, w * 0.34f, h * 0.26f)

            use dropPen =
                new Pen(Color.FromArgb(120, 190, 255), 1.8f, StartCap = LineCap.Round, EndCap = LineCap.Round)

            g.DrawLine(dropPen, x + w * 0.32f, y + h * 0.64f, x + w * 0.26f, y + h * 0.82f)
            g.DrawLine(dropPen, x + w * 0.52f, y + h * 0.64f, x + w * 0.46f, y + h * 0.82f)
            g.DrawLine(dropPen, x + w * 0.70f, y + h * 0.64f, x + w * 0.64f, y + h * 0.82f)

        | Info ->
            g.DrawEllipse(pen, x + w * 0.12f, y + h * 0.12f, w * 0.76f, h * 0.76f)
            g.DrawLine(pen, x + w * 0.5f, y + h * 0.44f, x + w * 0.5f, y + h * 0.70f)
            g.FillEllipse(br, x + w * 0.45f, y + h * 0.26f, w * 0.10f, h * 0.10f)
        | CalendarIcon ->
            g.DrawRectangle(pen, x + w * 0.14f, y + h * 0.22f, w * 0.72f, h * 0.64f)
            g.DrawLine(pen, x + w * 0.14f, y + h * 0.42f, x + w * 0.86f, y + h * 0.42f)
            g.DrawLine(pen, x + w * 0.32f, y + h * 0.12f, x + w * 0.32f, y + h * 0.28f)
            g.DrawLine(pen, x + w * 0.68f, y + h * 0.12f, x + w * 0.68f, y + h * 0.28f)
        | SunIcon ->
            g.DrawEllipse(pen, x + w * 0.30f, y + h * 0.30f, w * 0.40f, h * 0.40f)

            for i in 0..7 do
                let ang = float i * Math.PI / 4.0
                let cx, cy = x + w * 0.5f, y + h * 0.5f
                let x1 = cx + float32 (Math.Cos ang) * w * 0.32f
                let y1 = cy + float32 (Math.Sin ang) * h * 0.32f
                let x2 = cx + float32 (Math.Cos ang) * w * 0.46f
                let y2 = cy + float32 (Math.Sin ang) * h * 0.46f
                g.DrawLine(pen, x1, y1, x2, y2)
        | MoonIcon ->
            use p1 = new GraphicsPath()
            p1.AddEllipse(x + w * 0.20f, y + h * 0.16f, w * 0.60f, h * 0.68f)
            use p2 = new GraphicsPath()
            p2.AddEllipse(x + w * 0.42f, y + h * 0.10f, w * 0.52f, h * 0.60f)
            use rgn = new Region(p1)
            rgn.Exclude(p2)
            g.FillRegion(br, rgn)
        | Sparkle ->
            let cx, cy = x + w * 0.5f, y + h * 0.5f

            let pts =
                [|
                    PointF(cx, y + h * 0.08f)
                    PointF(cx + w * 0.12f, cy - h * 0.12f)
                    PointF(x + w * 0.92f, cy)
                    PointF(cx + w * 0.12f, cy + h * 0.12f)
                    PointF(cx, y + h * 0.92f)
                    PointF(cx - w * 0.12f, cy + h * 0.12f)
                    PointF(x + w * 0.08f, cy)
                    PointF(cx - w * 0.12f, cy - h * 0.12f)
                |]

            g.FillPolygon(br, pts)
        | DownloadIcon ->
            g.DrawLine(pen, x + w * 0.5f, y + h * 0.12f, x + w * 0.5f, y + h * 0.62f)
            g.DrawLine(pen, x + w * 0.30f, y + h * 0.44f, x + w * 0.5f, y + h * 0.64f)
            g.DrawLine(pen, x + w * 0.70f, y + h * 0.44f, x + w * 0.5f, y + h * 0.64f)
            g.DrawLine(pen, x + w * 0.16f, y + h * 0.86f, x + w * 0.84f, y + h * 0.86f)
        | UploadIcon ->
            g.DrawLine(pen, x + w * 0.5f, y + h * 0.66f, x + w * 0.5f, y + h * 0.16f)
            g.DrawLine(pen, x + w * 0.30f, y + h * 0.34f, x + w * 0.5f, y + h * 0.14f)
            g.DrawLine(pen, x + w * 0.70f, y + h * 0.34f, x + w * 0.5f, y + h * 0.14f)
            g.DrawLine(pen, x + w * 0.16f, y + h * 0.86f, x + w * 0.84f, y + h * 0.86f)
        | ClockIcon ->
            g.DrawEllipse(pen, x + w * 0.12f, y + h * 0.12f, w * 0.76f, h * 0.76f)
            g.DrawLine(pen, x + w * 0.5f, y + h * 0.5f, x + w * 0.5f, y + h * 0.28f)
            g.DrawLine(pen, x + w * 0.5f, y + h * 0.5f, x + w * 0.68f, y + h * 0.60f)

    type private DoubleBufferedPanel() as this =
        inherit Panel()

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent

    type private DoubleBufferedTableLayoutPanel() as this =
        inherit TableLayoutPanel()

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent

    type private DoubleBufferedFlowLayoutPanel() as this =
        inherit FlowLayoutPanel()

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent

    type private GlassForm() as this =
        inherit Form()

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer,
                true
            )

    type private PageTransitionOverlay() as this =
        inherit Control()
        let mutable prevBmp: Bitmap option = None
        let mutable nextBmp: Bitmap option = None

        let mutable bgProvider: (unit -> Bitmap option * Point * Size) =
            fun () -> None, Point.Empty, Size.Empty

        let mutable progress = 1.0f
        let mutable active = false

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.Opaque,
                true
            )

            this.Visible <- false

        member _.SetBackgroundProvider(fn) = bgProvider <- fn
        member _.IsAnimating = active

        member this.ShowFrozen(prev: Bitmap) =
            prevBmp
            |> Option.iter (fun b ->
                if not (obj.ReferenceEquals(b, prev)) then
                    b.Dispose())

            nextBmp |> Option.iter (fun b -> b.Dispose())
            prevBmp <- Some prev
            nextBmp <- None
            progress <- 0.0f
            active <- true
            this.Visible <- true
            this.BringToFront()
            this.Update()

        member this.Start(prev: Bitmap, next: Bitmap) =
            prevBmp
            |> Option.iter (fun b ->
                if not (obj.ReferenceEquals(b, prev)) then
                    b.Dispose())

            nextBmp
            |> Option.iter (fun b ->
                if not (obj.ReferenceEquals(b, next)) then
                    b.Dispose())

            prevBmp <- Some prev
            nextBmp <- Some next
            progress <- 0.0f
            active <- true
            this.Visible <- true
            this.BringToFront()
            this.Invalidate()

        member this.Finish() =
            active <- false
            this.Visible <- false
            prevBmp |> Option.iter (fun b -> b.Dispose())
            nextBmp |> Option.iter (fun b -> b.Dispose())
            prevBmp <- None
            nextBmp <- None

        member this.StepAnimation(enabled: bool) =
            if active then
                if not enabled then
                    this.Finish()
                else
                    progress <- min 1.0f (progress + 0.095f)

                    if progress >= 1.0f then
                        this.Finish()
                    else
                        this.Invalidate()

        override this.Dispose(disposing: bool) =
            if disposing then
                prevBmp |> Option.iter (fun b -> b.Dispose())
                nextBmp |> Option.iter (fun b -> b.Dispose())

            base.Dispose(disposing)

        override this.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            let bgOpt, offset, formSz = bgProvider ()

            match bgOpt with
            | Some bg ->
                let src = Rectangle(offset.X, offset.Y, this.Width, this.Height)
                g.DrawImage(bg, this.ClientRectangle, src, GraphicsUnit.Pixel)
            | None ->
                let fullR =
                    Rectangle(-offset.X, -offset.Y, max 10 formSz.Width, max 10 formSz.Height)

                use brush =
                    new LinearGradientBrush(fullR, Color.FromArgb(24, 19, 54), Color.FromArgb(104, 46, 88), 35.0f)

                g.FillRectangle(brush, this.ClientRectangle)

            let inv = 1.0f - progress
            let ease = 1.0f - inv * inv * inv

            let drawAlpha (bmp: Bitmap) (alpha: float32) (dx: float32) =
                if alpha > 0.01f then
                    let cm = ColorMatrix(Matrix33 = max 0.0f (min 1.0f alpha))
                    use ia = new ImageAttributes()
                    ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap)
                    let dest = Rectangle(int dx, 0, bmp.Width, bmp.Height)
                    g.DrawImage(bmp, dest, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia)

            prevBmp |> Option.iter (fun b -> drawAlpha b (1.0f - ease) (-22.0f * ease))
            nextBmp |> Option.iter (fun b -> drawAlpha b ease (26.0f * (1.0f - ease)))

    type private GlassButton(text: string, baseColor: Color, icon: IconKind option, ?isGradient: bool, ?radius: int) as this
        =
        inherit Control()
        let mutable hover = 0.0f
        let mutable hovered = false
        let mutable pressed = false
        let mutable btnColor = baseColor
        let mutable active = false
        let grad = defaultArg isGradient false
        let rad = defaultArg radius 11

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent
            this.ForeColor <- Color.White
            this.Font <- new Font("Segoe UI", 9.5f, FontStyle.Bold)
            this.Cursor <- Cursors.Hand
            this.Text <- text
            this.Height <- 38

        member _.BaseColor
            with get () = btnColor
            and set (v) =
                btnColor <- v
                this.Invalidate()

        member _.IsActive
            with get () = active
            and set (v) =
                active <- v
                this.Invalidate()

        member _.IsAnimating = (hovered && hover < 0.99f) || (not hovered && hover > 0.01f)

        member _.StepAnimation(enabled: bool) =
            let target = if hovered then 1.0f else 0.0f

            if not enabled then
                if hover <> target then
                    hover <- target
                    this.Invalidate()
            elif abs (hover - target) > 0.01f then
                hover <- lerp hover target 0.22f
                this.Invalidate()

        override _.OnMouseEnter _ =
            hovered <- true
            this.Invalidate()

        override _.OnMouseLeave _ =
            hovered <- false
            pressed <- false
            this.Invalidate()

        override _.OnMouseDown e =
            if e.Button = MouseButtons.Left then
                pressed <- true
                this.Invalidate()

        override _.OnMouseUp _ =
            pressed <- false
            this.Invalidate()

        override _.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let r = Rectangle(1, 1, max 4 (this.Width - 3), max 4 (this.Height - 3))
            use path = roundedPath r rad

            let c =
                let boost = if pressed then -18 else int (hover * 26.0f)
                let rr = max 0 (min 255 (int btnColor.R + boost))
                let gg = max 0 (min 255 (int btnColor.G + boost))
                let bb = max 0 (min 255 (int btnColor.B + boost))
                Color.FromArgb(int btnColor.A, rr, gg, bb)

            if grad then
                let c2 =
                    Color.FromArgb(int c.A, max 0 (int c.R - 26), max 0 (int c.G - 22), min 255 (int c.B + 10))

                use br = new LinearGradientBrush(r, c, c2, 0.0f)
                g.FillPath(br, path)
            else
                use br = new SolidBrush(c)
                g.FillPath(br, path)

            if active || hover > 0.02f then
                let alpha = if active then 75 else int (hover * 55.0f)
                use pen = new Pen(Color.FromArgb(alpha, 255, 255, 255), 1.0f)
                g.DrawPath(pen, path)

            let iconSize = 15.0f
            let textSize = g.MeasureString(this.Text, this.Font)
            let hasIcon = icon.IsSome
            let totalW = (if hasIcon then iconSize + 7.0f else 0.0f) + textSize.Width
            let startX = max 12.0f ((float32 this.Width - totalW) / 2.0f)
            let mutable textX = startX

            match icon with
            | Some ik ->
                drawIcon
                    g
                    ik
                    (RectangleF(startX, (float32 this.Height - iconSize) / 2.0f, iconSize, iconSize))
                    this.ForeColor

                textX <- startX + iconSize + 7.0f
            | None -> ()

            let textY = (float32 this.Height - textSize.Height) / 2.0f
            use tb = new SolidBrush(this.ForeColor)
            g.DrawString(this.Text, this.Font, tb, textX, textY)

    type private SidebarNavButton(text: string, icon: IconKind) as this =
        inherit Control()
        let mutable hover = 0.0f
        let mutable hovered = false
        let mutable active = false
        let mutable accent = defaultPurple
        let regularFont = new Font("Segoe UI", 10.0f, FontStyle.Regular)
        let boldFont = new Font("Segoe UI", 10.0f, FontStyle.Bold)

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent
            this.ForeColor <- Color.White
            this.Cursor <- Cursors.Hand
            this.Text <- text
            this.Size <- Size(168, 42)

        member _.IsActive
            with get () = active
            and set (v) =
                active <- v
                this.Invalidate()

        member _.Accent
            with get () = accent
            and set (v) =
                accent <- v
                this.Invalidate()

        override _.Dispose(disposing: bool) =
            if disposing then
                regularFont.Dispose()
                boldFont.Dispose()

            base.Dispose(disposing)

        member _.IsAnimating = (hovered && hover < 0.99f) || (not hovered && hover > 0.01f)

        member _.StepAnimation(enabled: bool) =
            let target = if hovered then 1.0f else 0.0f

            if not enabled then
                if hover <> target then
                    hover <- target
                    this.Invalidate()
            elif abs (hover - target) > 0.01f then
                hover <- lerp hover target 0.22f
                this.Invalidate()

        override _.OnMouseEnter _ =
            hovered <- true
            this.Invalidate()

        override _.OnMouseLeave _ =
            hovered <- false
            this.Invalidate()

        override _.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let r = Rectangle(2, 2, this.Width - 4, this.Height - 4)
            use path = roundedPath r 11

            if active then
                let c2 =
                    Color.FromArgb(
                        245,
                        max 0 (int accent.R - 30),
                        max 0 (int accent.G - 25),
                        min 255 (int accent.B + 10)
                    )

                use br = new LinearGradientBrush(r, accent, c2, 0.0f)
                g.FillPath(br, path)
            elif hover > 0.01f then
                use br = new SolidBrush(Color.FromArgb(int (hover * 45.0f), 255, 255, 255))
                g.FillPath(br, path)

            let iconColor =
                if active then
                    Color.White
                else
                    blendColor muted Color.White hover

            drawIcon g icon (RectangleF(16.0f, float32 this.Height / 2.0f - 8.0f, 16.0f, 16.0f)) iconColor

            let textColor =
                if active then
                    Color.White
                else
                    blendColor (Color.FromArgb(225, 222, 242)) Color.White hover

            let f = if active then boldFont else regularFont
            use tb = new SolidBrush(textColor)
            let sz = g.MeasureString(this.Text, f)
            g.DrawString(this.Text, f, tb, 42.0f, (float32 this.Height - sz.Height) / 2.0f)

    type private GlassSelectRenderer(accentColor: unit -> Color, themeGetter: unit -> Theme, selectedIdxGetter: unit -> int) =
        inherit ToolStripProfessionalRenderer()
        override _.OnRenderToolStripBackground e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            let bg =
                match themeGetter () with
                | Light -> Color.FromArgb(248, 246, 255)
                | _ -> Color.FromArgb(30, 27, 58)
            use br = new SolidBrush(bg)
            g.FillRectangle(br, e.AffectedBounds)
        override _.OnRenderToolStripBorder e =
            let r = Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1)
            let border =
                match themeGetter () with
                | Light -> Color.FromArgb(80, 90, 84, 150)
                | _ -> Color.FromArgb(70, 255, 255, 255)
            use pen = new Pen(border, 1.0f)
            e.Graphics.DrawRectangle(pen, r)
        override _.OnRenderMenuItemBackground e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            let idx =
                match e.Item.Tag with
                | :? int as i -> i
                | _ -> -1
            let isSel = idx = selectedIdxGetter ()
            let r = Rectangle(4, 2, e.Item.Width - 8, e.Item.Height - 4)
            use p = roundedPath r 8
            if e.Item.Selected then
                let acc = accentColor ()
                use br = new SolidBrush(Color.FromArgb(215, acc))
                g.FillPath(br, p)
            elif isSel then
                let acc = accentColor ()
                use br = new SolidBrush(Color.FromArgb(70, acc))
                g.FillPath(br, p)
        override _.OnRenderItemText e =
            let g = e.Graphics
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let isLight = themeGetter () = Light && not e.Item.Selected
            let tc = if isLight then Color.FromArgb(30, 27, 54) else Color.White
            use br = new SolidBrush(tc)
            let sf = new StringFormat(LineAlignment = StringAlignment.Center)
            let rect = RectangleF(float32 e.TextRectangle.X + 4.0f, 0.0f, float32 e.TextRectangle.Width, float32 e.Item.Height)
            g.DrawString(e.Item.Text, e.Item.Font, br, rect, sf)

    type private GlassSelectControl(items: string array) as this =
        inherit Control()
        let mutable selectedIndex = 0
        let mutable theme = Sunset
        let mutable accent = defaultPurple
        let mutable hovered = false
        let mutable hover = 0.0f
        let changed = Event<unit>()
        let font = new Font("Segoe UI", 9.5f)
        let menu = new ContextMenuStrip(ShowImageMargin = false, ShowCheckMargin = false, DropShadowEnabled = true)

        do
            this.DoubleBuffered <- true
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )
            this.BackColor <- Color.Transparent
            this.ForeColor <- Color.White
            this.Cursor <- Cursors.Hand
            menu.Renderer <- new GlassSelectRenderer((fun () -> accent), (fun () -> theme), (fun () -> selectedIndex))
            menu.Font <- font
            for i, text in items |> Array.indexed do
                let mi = new ToolStripMenuItem(text, Tag = i, AutoSize = false, Size = Size(124, 32))
                mi.Click.Add(fun _ ->
                    if selectedIndex <> i then
                        selectedIndex <- i
                        this.Invalidate()
                        changed.Trigger())
                menu.Items.Add(mi) |> ignore

        member _.SelectedIndexChanged = changed.Publish
        member _.SelectedIndex
            with get () = selectedIndex
            and set (v: int) =
                if v >= 0 && v < items.Length && selectedIndex <> v then
                    selectedIndex <- v
                    this.Invalidate()
                    changed.Trigger()
        member _.Theme with get () = theme and set (v) = theme <- v; this.Invalidate()
        member _.Accent with get () = accent and set (v) = accent <- v; this.Invalidate()
        member _.IsAnimating = (hovered && hover < 0.99f) || (not hovered && hover > 0.01f)
        member _.StepAnimation(enabled: bool) =
            let target = if hovered then 1.0f else 0.0f
            if not enabled then
                if hover <> target then hover <- target; this.Invalidate()
            elif abs (hover - target) > 0.01f then
                hover <- lerp hover target 0.22f
                this.Invalidate()
        override _.Dispose(disposing: bool) =
            if disposing then
                menu.Dispose()
                font.Dispose()
            base.Dispose(disposing)
        override _.OnMouseEnter _ = hovered <- true; this.Invalidate()
        override _.OnMouseLeave _ = hovered <- false; this.Invalidate()
        override _.OnMouseDown e =
            if e.Button = MouseButtons.Left then
                for item in menu.Items do
                    item.Width <- max 112 this.Width
                menu.Show(this, Point(0, this.Height + 4))
        override _.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let r = Rectangle(1, 1, max 6 (this.Width - 3), max 6 (this.Height - 3))
            drawGlassCard g r 18 theme
            if hover > 0.02f then
                use p = roundedPath r 18
                use pen = new Pen(Color.FromArgb(int (hover * 85.0f), accent), 1.2f)
                g.DrawPath(pen, p)
            let textColor = if theme = Light then Color.FromArgb(30, 27, 54) else Color.White
            let arrowColor = if theme = Light then Color.FromArgb(85, 80, 115) else blendColor muted Color.White hover
            use tb = new SolidBrush(textColor)
            let label = if selectedIndex >= 0 && selectedIndex < items.Length then items[selectedIndex] else ""
            let sf = new StringFormat(LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap)
            g.DrawString(label, font, tb, RectangleF(14.0f, 0.0f, float32 (this.Width - 36), float32 this.Height), sf)
            let cx = float32 (this.Width - 18)
            let cy = float32 this.Height / 2.0f - 1.5f
            use ap = new Pen(arrowColor, 1.7f, LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round)
            g.DrawLine(ap, cx - 4.0f, cy, cx, cy + 4.0f)
            g.DrawLine(ap, cx, cy + 4.0f, cx + 4.0f, cy)

    type private ThemeSwitch() as this =
        inherit Control()
        let mutable current = Sunset
        let mutable accent = defaultPurple
        let changed = Event<Theme>()
        let items = [| (Light, "Light", SunIcon); (Dark, "Dark", MoonIcon); (Sunset, "Dynamic", Sparkle) |]
        let font = new Font("Segoe UI", 9.0f, FontStyle.Bold)

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent
            this.Cursor <- Cursors.Hand
            this.Size <- Size(222, 40)

        member _.ThemeChanged = changed.Publish

        member _.Current
            with get () = current
            and set (v) =
                current <- v
                this.Invalidate()

        member _.Accent
            with get () = accent
            and set (v) =
                accent <- v
                this.Invalidate()

        override _.Dispose(disposing: bool) =
            if disposing then
                font.Dispose()

            base.Dispose(disposing)

        override _.OnMouseDown e =
            let segW = max 1 (this.Width / 3)
            let idx = max 0 (min 2 (e.X / segW))
            let (t, _, _) = items[idx]

            if t <> current then
                current <- t
                this.Invalidate()
                changed.Trigger t

        override _.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let r = Rectangle(0, 0, this.Width - 1, this.Height - 1)
            use bgPath = roundedPath r 14
            use bgBr = new SolidBrush(Color.FromArgb(40, 255, 255, 255))
            g.FillPath(bgBr, bgPath)
            let segW = this.Width / 3

            for i in 0..2 do
                let (t, label, ik) = items[i]
                let seg = Rectangle(i * segW + 2, 2, segW - 4, this.Height - 5)
                let isActive = (t = current)

                if isActive then
                    use sp = roundedPath seg 12

                    let c2 =
                        Color.FromArgb(
                            255,
                            max 0 (int accent.R - 30),
                            max 0 (int accent.G - 25),
                            min 255 (int accent.B + 10)
                        )

                    use sb = new LinearGradientBrush(seg, accent, c2, 0.0f)
                    g.FillPath(sb, sp)

                let col = if isActive then Color.White else muted
                let sz = g.MeasureString(label, font)
                let total = 14.0f + 5.0f + sz.Width
                let sx = float32 seg.X + (float32 seg.Width - total) / 2.0f
                drawIcon g ik (RectangleF(sx, float32 seg.Y + (float32 seg.Height - 14.0f) / 2.0f, 14.0f, 14.0f)) col
                use tb = new SolidBrush(col)
                g.DrawString(label, font, tb, sx + 19.0f, float32 seg.Y + (float32 seg.Height - sz.Height) / 2.0f)

    let private photoCache = Dictionary<string, Bitmap>()

    let private getCachedPhoto (pathOpt: string option) =
        match pathOpt with
        | Some p when not (String.IsNullOrWhiteSpace p) && File.Exists p ->
            match photoCache.TryGetValue p with
            | true, bmp -> Some bmp
            | false, _ ->
                try
                    use fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    use raw = Image.FromStream(fs)
                    let bmp = new Bitmap(raw)
                    photoCache[p] <- bmp
                    Some bmp
                with _ ->
                    None
        | _ -> None

    let private drawAvatar (g: Graphics) (contact: Contact) (rect: RectangleF) (fontSize: float32) =
        let color = avatarPalette[abs contact.Id % avatarPalette.Length]

        match getCachedPhoto contact.PhotoPath with
        | Some bmp ->
            use gp = new GraphicsPath()
            gp.AddEllipse(rect)
            let state = g.Save()
            g.SetClip(gp)
            g.DrawImage(bmp, rect)
            g.Restore(state)
            use ring = new Pen(Color.FromArgb(120, 255, 255, 255), 1.5f)
            g.DrawEllipse(ring, rect)
        | None ->
            let c2 =
                Color.FromArgb(255, max 0 (int color.R - 25), max 0 (int color.G - 20), min 255 (int color.B + 15))

            use br = new LinearGradientBrush(rect, color, c2, 45.0f)
            g.FillEllipse(br, rect)

            let initial =
                if String.IsNullOrWhiteSpace contact.Name then
                    "?"
                else
                    contact.Name.Trim().Substring(0, 1).ToUpperInvariant()

            use f = new Font("Segoe UI", fontSize, FontStyle.Bold)
            let sz = g.MeasureString(initial, f)

            g.DrawString(
                initial,
                f,
                Brushes.White,
                rect.X + (rect.Width - sz.Width) / 2.0f,
                rect.Y + (rect.Height - sz.Height) / 2.0f
            )

    type private ContactsTableControl() as this =
        inherit Control()
        let mutable contacts: Contact array = [||]
        let mutable selectedId: int option = None
        let mutable hoverIndex = -1
        let mutable scrollOffset = 0
        let mutable selectionY = -1.0f
        let mutable targetSelectionY = -1.0f
        let mutable staggerProgress = 1.0f
        let mutable accent = defaultPurple
        let mutable theme = Dark
        let mutable searchHost: Control option = None
        let mutable modeHost: Control option = None
        let titleH = 60
        let headerH = 100
        let rowH = 40
        let selectedChanged = Event<int option>()
        let doubleClicked = Event<unit>()

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent
            this.Font <- new Font("Segoe UI", 10.0f)

        member _.SelectionChanged = selectedChanged.Publish
        member _.RowDoubleClicked = doubleClicked.Publish

        member _.Accent
            with get () = accent
            and set (v) =
                accent <- v
                this.Invalidate()

        member _.Theme
            with get () = theme
            and set (v) =
                theme <- v
                this.Invalidate()

        member private this.LayoutHeaderControls() =
            let pad = 18
            let comboW = 108
            let searchW = max 130 (min 280 (this.Width - pad * 2 - 190 - comboW - 10))

            match searchHost with
            | Some s -> s.Bounds <- Rectangle(this.Width - pad - searchW, 11, searchW, 38)
            | None -> ()

            match modeHost with
            | Some m -> m.Bounds <- Rectangle(this.Width - pad - searchW - 10 - comboW, 11, comboW, 38)
            | None -> ()

        member this.SetHeaderControls(search: Control, mode: Control) =
            searchHost <- Some search
            modeHost <- Some mode
            this.Controls.Add search
            this.Controls.Add mode
            this.LayoutHeaderControls()

        member _.SelectedId
            with get () = selectedId
            and set (v) =
                selectedId <- v
                let idx = contacts |> Array.tryFindIndex (fun c -> Some c.Id = selectedId)

                match idx with
                | Some i ->
                    targetSelectionY <- float32 (headerH + i * rowH - scrollOffset)

                    if selectionY < 0.0f then
                        selectionY <- targetSelectionY

                    this.EnsureVisible(i)
                | None -> targetSelectionY <- -1.0f

                this.Invalidate()

        member this.SetData(items: Contact list, animateRows: bool) =
            contacts <- items |> Array.ofList
            let maxScroll = max 0 (contacts.Length * rowH - max 0 (this.Height - headerH - 12))
            scrollOffset <- min scrollOffset maxScroll

            if animateRows then
                staggerProgress <- 0.0f

            let idx = contacts |> Array.tryFindIndex (fun c -> Some c.Id = selectedId)

            match idx with
            | Some i ->
                targetSelectionY <- float32 (headerH + i * rowH - scrollOffset)

                if selectionY < 0.0f then
                    selectionY <- targetSelectionY
            | None ->
                targetSelectionY <- -1.0f
                selectionY <- -1.0f

            this.Invalidate()

        member private this.EnsureVisible(idx: int) =
            let viewH = max rowH (this.Height - headerH - 12)
            let top = idx * rowH
            let bottom = top + rowH

            if top < scrollOffset then
                scrollOffset <- top
            elif bottom > scrollOffset + viewH then
                scrollOffset <- bottom - viewH

            targetSelectionY <- float32 (headerH + idx * rowH - scrollOffset)

        member _.IsAnimating =
            staggerProgress < 0.99f
            || (targetSelectionY >= 0.0f && abs (selectionY - targetSelectionY) > 0.5f)

        member _.StepAnimation(enabled: bool) =
            let mutable changed = false

            if not enabled then
                if staggerProgress <> 1.0f then
                    staggerProgress <- 1.0f
                    changed <- true

                if targetSelectionY >= 0.0f && selectionY <> targetSelectionY then
                    selectionY <- targetSelectionY
                    changed <- true
            else
                if staggerProgress < 0.99f then
                    staggerProgress <- min 1.0f (staggerProgress + 0.065f)
                    changed <- true

                if targetSelectionY >= 0.0f && abs (selectionY - targetSelectionY) > 0.4f then
                    selectionY <- lerp selectionY targetSelectionY 0.25f
                    changed <- true
                elif targetSelectionY >= 0.0f && selectionY <> targetSelectionY then
                    selectionY <- targetSelectionY
                    changed <- true

            if changed then
                this.Invalidate()

        override this.OnMouseMove e =
            let idx =
                if e.Y < headerH then
                    -1
                else
                    (e.Y - headerH + scrollOffset) / rowH

            let valid = if idx >= 0 && idx < contacts.Length then idx else -1

            if valid <> hoverIndex then
                hoverIndex <- valid
                this.Cursor <- (if valid >= 0 then Cursors.Hand else Cursors.Default)
                this.Invalidate()

        override this.OnMouseLeave _ =
            if hoverIndex <> -1 then
                hoverIndex <- -1
                this.Cursor <- Cursors.Default
                this.Invalidate()

        override this.OnMouseDown e =
            this.Focus() |> ignore

            if e.Button = MouseButtons.Left && e.Y >= headerH then
                let idx = (e.Y - headerH + scrollOffset) / rowH

                if idx >= 0 && idx < contacts.Length then
                    let c = contacts[idx]
                    this.SelectedId <- Some c.Id
                    selectedChanged.Trigger(Some c.Id)

        override this.OnDoubleClick _ =
            if selectedId.IsSome then
                doubleClicked.Trigger()

        override this.OnMouseWheel e =
            let maxScroll = max 0 (contacts.Length * rowH - max 0 (this.Height - headerH - 12))

            if maxScroll > 0 then
                scrollOffset <- max 0 (min maxScroll (scrollOffset - e.Delta / 3))

                match contacts |> Array.tryFindIndex (fun c -> Some c.Id = selectedId) with
                | Some i ->
                    targetSelectionY <- float32 (headerH + i * rowH - scrollOffset)
                    selectionY <- targetSelectionY
                | None -> ()

                this.Invalidate()

        override this.OnResize e =
            base.OnResize e
            let maxScroll = max 0 (contacts.Length * rowH - max 0 (this.Height - headerH - 12))
            scrollOffset <- min scrollOffset maxScroll
            this.LayoutHeaderControls()
            this.Invalidate()

        override this.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let rect = Rectangle(1, 1, max 6 (this.Width - 3), max 6 (this.Height - 3))
            drawGlassCard g rect 14 theme

            // Title row
            use titleFont = new Font("Segoe UI", 12.5f, FontStyle.Bold)
            drawIcon g People (RectangleF(20.0f, 19.0f, 22.0f, 22.0f)) Color.White
            g.DrawString(sprintf "Contacts (%d)" contacts.Length, titleFont, Brushes.White, 50.0f, 17.0f)

            // Column header band
            let bandRect = Rectangle(12, titleH, max 10 (this.Width - 24), headerH - titleH - 4)
            use bandPath = roundedPath bandRect 8
            use bandBr = new SolidBrush(Color.FromArgb(38, 255, 255, 255))
            g.FillPath(bandBr, bandPath)

            let numX = 24.0f
            let col1X = 64.0f
            let col2X = float32 this.Width * 0.40f
            let col3X = float32 this.Width * 0.67f
            use hdrFont = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            use hdrBr = new SolidBrush(Color.FromArgb(225, 220, 245))
            let hy = float32 titleH + 9.0f
            g.DrawString("#", hdrFont, hdrBr, numX, hy)
            drawIcon g User (RectangleF(col1X, hy + 2.0f, 14.0f, 14.0f)) muted
            g.DrawString("Name", hdrFont, hdrBr, col1X + 20.0f, hy)
            drawIcon g Phone (RectangleF(col2X, hy + 2.0f, 14.0f, 14.0f)) muted
            g.DrawString("Phone", hdrFont, hdrBr, col2X + 20.0f, hy)
            drawIcon g Mail (RectangleF(col3X, hy + 2.0f, 14.0f, 14.0f)) muted
            g.DrawString("Email", hdrFont, hdrBr, col3X + 20.0f, hy)

            let bodyRect =
                Rectangle(4, headerH, max 4 (this.Width - 8), max 4 (this.Height - headerH - 8))

            let state = g.Save()
            g.SetClip(bodyRect)

            if contacts.Length = 0 then
                use emptyF = new Font("Segoe UI", 11.0f)
                use emptyBr = new SolidBrush(muted)
                let msg = "No contacts found. Click 'Add Contact' to add one."
                let sz = g.MeasureString(msg, emptyF)
                g.DrawString(msg, emptyF, emptyBr, (float32 this.Width - sz.Width) / 2.0f, float32 headerH + 60.0f)
            else
                if targetSelectionY >= 0.0f then
                    let selRect = Rectangle(12, int selectionY + 3, max 10 (this.Width - 24), rowH - 6)
                    use selPath = roundedPath selRect 9
                    let c1 = Color.FromArgb(215, accent)

                    let c2 =
                        Color.FromArgb(
                            180,
                            max 0 (int accent.R - 35),
                            max 0 (int accent.G - 30),
                            min 255 (int accent.B + 10)
                        )

                    use selBr = new LinearGradientBrush(selRect, c1, c2, 0.0f)
                    g.FillPath(selBr, selPath)
                    use selBorder = new Pen(Color.FromArgb(80, 255, 255, 255), 1.0f)
                    g.DrawPath(selBorder, selPath)

                use rowFont = new Font("Segoe UI", 10.0f)
                use rowBold = new Font("Segoe UI", 10.0f, FontStyle.Bold)

                use fmt =
                    new StringFormat(
                        Trimming = StringTrimming.EllipsisCharacter,
                        FormatFlags = StringFormatFlags.NoWrap
                    )

                for i = 0 to contacts.Length - 1 do
                    let y = headerH + i * rowH - scrollOffset

                    if y + rowH >= headerH && y <= this.Height then
                        let c = contacts[i]
                        let rowT = max 0.0f (min 1.0f ((staggerProgress - float32 i * 0.05f) / 0.55f))
                        let yOff = (1.0f - rowT) * 12.0f
                        let alpha = int (rowT * 255.0f)
                        let isSel = Some c.Id = selectedId

                        if i % 2 = 1 && not isSel then
                            let zr = Rectangle(12, y + 2, max 10 (this.Width - 24), rowH - 4)
                            use zp = roundedPath zr 8
                            use zb = new SolidBrush(Color.FromArgb(14, 255, 255, 255))
                            g.FillPath(zb, zp)

                        if i = hoverIndex && not isSel then
                            let hr = Rectangle(12, y + 2, max 10 (this.Width - 24), rowH - 4)
                            use hp = roundedPath hr 8
                            use hb = new SolidBrush(Color.FromArgb(30, 255, 255, 255))
                            g.FillPath(hb, hp)

                        let ry = float32 y + yOff
                        use txtBr = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255))
                        use subBr = new SolidBrush(Color.FromArgb(alpha, 224, 220, 240))
                        let textY = ry + 10.0f

                        g.DrawString(string (i + 1), rowFont, subBr, numX, textY)

                        g.DrawString(
                            c.Name,
                            (if isSel then rowBold else rowFont),
                            txtBr,
                            RectangleF(col1X, textY, max 20.0f (col2X - col1X - 12.0f), 22.0f),
                            fmt
                        )

                        g.DrawString(
                            c.Phone,
                            rowFont,
                            subBr,
                            RectangleF(col2X, textY, max 20.0f (col3X - col2X - 12.0f), 22.0f),
                            fmt
                        )

                        g.DrawString(
                            (if String.IsNullOrWhiteSpace c.Email then "—" else c.Email),
                            rowFont,
                            subBr,
                            RectangleF(col3X, textY, max 20.0f (float32 this.Width - col3X - 22.0f), 22.0f),
                            fmt
                        )

                let totalH = contacts.Length * rowH
                let viewH = this.Height - headerH - 12

                if totalH > viewH && viewH > 20 then
                    let barH = max 24 (viewH * viewH / totalH)
                    let barY = headerH + 4 + (scrollOffset * (viewH - barH) / max 1 (totalH - viewH))
                    use sbPath = roundedPath (Rectangle(this.Width - 9, barY, 4, barH)) 2
                    use sbBr = new SolidBrush(Color.FromArgb(75, 255, 255, 255))
                    g.FillPath(sbBr, sbPath)

            g.Restore(state)

    type private DetailCardControl() as this =
        inherit Control()
        let mutable current: Contact option = None
        let mutable fade = 1.0f
        let mutable theme = Dark
        let mutable accent = defaultPurple

        let editBtn =
            new GlassButton("Edit", Color.FromArgb(46, 255, 255, 255), Some Edit, false, 10)

        // Kept for API compatibility; the delete action lives in the bottom action bar.
        let delBtn =
            new GlassButton("Delete", Color.FromArgb(168, 44, 58), Some Trash, true, 11)

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent
            editBtn.Size <- Size(92, 34)
            this.Controls.AddRange [| editBtn; delBtn |]
            editBtn.Visible <- false
            delBtn.Visible <- false

        member _.EditButton = editBtn
        member _.DeleteButton = delBtn

        member _.Theme
            with get () = theme
            and set (v) =
                theme <- v
                this.Invalidate()

        member _.Accent
            with get () = accent
            and set (v) =
                accent <- v
                this.Invalidate()

        member _.SetContact(cOpt: Contact option, animate: bool) =
            let changed =
                match current, cOpt with
                | Some a, Some b ->
                    a.Id <> b.Id
                    || a.Name <> b.Name
                    || a.Phone <> b.Phone
                    || a.Email <> b.Email
                    || a.PhotoPath <> b.PhotoPath
                | None, None -> false
                | _ -> true

            current <- cOpt
            editBtn.Visible <- cOpt.IsSome
            if changed && animate then fade <- 0.0f else fade <- 1.0f
            this.Invalidate()

        member _.IsAnimating = fade < 0.99f || editBtn.IsAnimating

        member _.StepAnimation(enabled: bool) =
            editBtn.StepAnimation(enabled)

            if not enabled then
                if fade <> 1.0f then
                    fade <- 1.0f
                    this.Invalidate()
            elif fade < 0.99f then
                fade <- min 1.0f (fade + 0.12f)
                this.Invalidate()

        override this.OnResize e =
            base.OnResize e
            editBtn.Bounds <- Rectangle(max 10 (this.Width - 18 - 92), 13, 92, 34)

        override this.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let rect = Rectangle(1, 1, max 6 (this.Width - 3), max 6 (this.Height - 3))
            drawGlassCard g rect 16 theme

            let glowR = Rectangle(this.Width - 130, -30, 160, 140)
            use gp = new GraphicsPath()
            gp.AddEllipse(glowR)
            use pgb = new PathGradientBrush(gp)
            pgb.CenterColor <- Color.FromArgb(65, accent)
            pgb.SurroundColors <- [| Color.FromArgb(0, accent) |]
            let st = g.Save()
            use cardClip = roundedPath rect 16
            g.SetClip(cardClip)
            g.FillPath(pgb, gp)
            g.Restore(st)

            // Card title
            use titleF = new Font("Segoe UI", 12.5f, FontStyle.Bold)
            drawIcon g User (RectangleF(20.0f, 19.0f, 22.0f, 22.0f)) Color.White
            g.DrawString("Contact Details", titleF, Brushes.White, 50.0f, 17.0f)

            let alpha = int (fade * 255.0f)
            let yShift = (1.0f - fade) * 8.0f

            match current with
            | None ->
                use circleBr = new SolidBrush(Color.FromArgb(45, 255, 255, 255))
                let cx = float32 this.Width / 2.0f - 36.0f
                g.FillEllipse(circleBr, cx, 84.0f, 72.0f, 72.0f)
                drawIcon g User (RectangleF(cx + 20.0f, 104.0f, 32.0f, 32.0f)) muted
                use f1 = new Font("Segoe UI", 13.0f, FontStyle.Bold)
                use f2 = new Font("Segoe UI", 9.5f)
                use b1 = new SolidBrush(Color.White)
                use b2 = new SolidBrush(muted)
                let t1 = "No contact selected"
                let t2 = "Select a contact from the table\nto view details, edit, or delete."
                let s1 = g.MeasureString(t1, f1)
                use sf = new StringFormat(Alignment = StringAlignment.Center)
                g.DrawString(t1, f1, b1, (float32 this.Width - s1.Width) / 2.0f, 174.0f)
                g.DrawString(t2, f2, b2, RectangleF(20.0f, 210.0f, float32 (this.Width - 40), 60.0f), sf)
            | Some c ->
                drawAvatar g c (RectangleF(22.0f, 72.0f + yShift, 92.0f, 92.0f)) 30.0f
                use nameF = new Font("Segoe UI", 15.0f, FontStyle.Bold)
                use nameBr = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255))

                use nameFmt =
                    new StringFormat(
                        Trimming = StringTrimming.EllipsisCharacter,
                        FormatFlags = StringFormatFlags.NoWrap
                    )

                g.DrawString(
                    c.Name,
                    nameF,
                    nameBr,
                    RectangleF(128.0f, 98.0f + yShift, float32 (max 40 (this.Width - 128 - 16)), 34.0f),
                    nameFmt
                )

                let drawRow (yPos: int) (ik: IconKind) (value: string) =
                    let cy = float32 yPos + yShift
                    use cb = new SolidBrush(Color.FromArgb(int (fade * 55.0f), 255, 255, 255))
                    g.FillEllipse(cb, 22.0f, cy, 36.0f, 36.0f)
                    drawIcon g ik (RectangleF(31.0f, cy + 9.0f, 18.0f, 18.0f)) (Color.FromArgb(alpha, 235, 232, 248))
                    use vf = new Font("Segoe UI", 10.5f)
                    use vb = new SolidBrush(Color.FromArgb(alpha, 245, 243, 255))

                    use vfmt =
                        new StringFormat(
                            Trimming = StringTrimming.EllipsisCharacter,
                            FormatFlags = StringFormatFlags.NoWrap
                        )

                    g.DrawString(
                        value,
                        vf,
                        vb,
                        RectangleF(70.0f, cy + 8.0f, float32 (max 40 (this.Width - 70 - 18)), 24.0f),
                        vfmt
                    )

                    use lp = new Pen(Color.FromArgb(int (fade * 28.0f), 255, 255, 255), 1.0f)
                    g.DrawLine(lp, 70.0f, cy + 43.0f, float32 (this.Width - 18), cy + 43.0f)

                drawRow 182 Phone c.Phone

                drawRow
                    228
                    Mail
                    (if String.IsNullOrWhiteSpace c.Email then
                         "No email"
                     else
                         c.Email)

                drawRow 274 CalendarIcon ("Added: " + c.CreatedAt.ToString("MMM dd, yyyy"))

    type private StatCardControl(title: string, icon: IconKind, iconBg: Color, ?isGreenValue: bool, ?prefixPlus: bool) as this
        =
        inherit Control()
        let mutable targetVal = 0
        let mutable displayVal = 0.0f
        let mutable theme = Dark
        let greenVal = defaultArg isGreenValue false
        let plusSign = defaultArg prefixPlus false

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent

        member _.Theme
            with get () = theme
            and set (v) =
                theme <- v
                this.Invalidate()

        member _.SetValue(v: int, animate: bool) =
            targetVal <- v

            if not animate then
                displayVal <- float32 v

            this.Invalidate()

        member _.IsAnimating = abs (displayVal - float32 targetVal) > 0.05f

        member _.StepAnimation(enabled: bool) =
            if not enabled then
                if displayVal <> float32 targetVal then
                    displayVal <- float32 targetVal
                    this.Invalidate()
            elif abs (displayVal - float32 targetVal) > 0.05f then
                displayVal <- lerp displayVal (float32 targetVal) 0.20f

                if abs (displayVal - float32 targetVal) < 0.25f then
                    displayVal <- float32 targetVal

                this.Invalidate()

        override _.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let rect = Rectangle(1, 1, max 6 (this.Width - 3), max 6 (this.Height - 3))
            drawGlassCard g rect 14 theme
            use tintPath = roundedPath rect 14
            use tintBr = new SolidBrush(Color.FromArgb(46, iconBg))
            g.FillPath(tintBr, tintPath)

            let boxSize = 46
            let boxRect = Rectangle(16, (this.Height - boxSize) / 2, boxSize, boxSize)
            use bp = roundedPath boxRect 12

            let c2 =
                Color.FromArgb(240, max 0 (int iconBg.R - 30), max 0 (int iconBg.G - 20), min 255 (int iconBg.B + 15))

            use bb = new LinearGradientBrush(boxRect, iconBg, c2, 45.0f)
            g.FillPath(bb, bp)
            drawIcon g icon (RectangleF(float32 boxRect.X + 12.0f, float32 boxRect.Y + 12.0f, 22.0f, 22.0f)) Color.White

            let textX = float32 (boxRect.Right + 14)
            use tf = new Font("Segoe UI", 9.5f, FontStyle.Regular)
            use tb = new SolidBrush(muted)
            g.DrawString(title, tf, tb, textX, float32 boxRect.Y + 2.0f)

            let shown = int (Math.Round(float displayVal))

            let valText =
                if plusSign && shown > 0 then
                    "+" + string shown
                else
                    string shown

            let valColor =
                if greenVal then
                    Color.FromArgb(72, 224, 138)
                else
                    Color.White

            use vf = new Font("Segoe UI", 21.0f, FontStyle.Bold)
            use vb = new SolidBrush(valColor)
            g.DrawString(valText, vf, vb, textX, float32 boxRect.Y + 19.0f)

    type private ClockWeatherCard() as this =
        inherit Control()
        let mutable tempText = "24°C"
        let mutable condText = "Partly Cloudy"
        let mutable locText = "Cairo, EG"
        let mutable weatherIcon = SunCloud
        let mutable theme = Dark

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent
            this.Size <- Size(380, 82)

        member _.Theme
            with get () = theme
            and set (v) =
                theme <- v
                this.Invalidate()

        member _.SetWeather(temp: string, cond: string, loc: string, icon: IconKind) =
            tempText <- temp
            condText <- cond
            locText <- loc
            weatherIcon <- icon
            this.Invalidate()

        override _.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
            let rect = Rectangle(1, 1, max 6 (this.Width - 3), max 6 (this.Height - 3))
            drawGlassCard g rect 14 theme

            let now = DateTime.Now
            use timeF = new Font("Segoe UI", 17.5f, FontStyle.Bold)
            use dateF = new Font("Segoe UI", 9.0f)
            use db = new SolidBrush(muted)
            drawIcon g ClockIcon (RectangleF(16.0f, 24.0f, 28.0f, 28.0f)) Color.White
            g.DrawString(now.ToString("hh:mm tt"), timeF, Brushes.White, 54.0f, 14.0f)
            g.DrawString(now.ToString("ddd, MMM dd, yyyy"), dateF, db, 56.0f, 47.0f)

            let divX = 200
            use divPen = new Pen(Color.FromArgb(45, 255, 255, 255), 1.0f)
            g.DrawLine(divPen, divX, 16, divX, this.Height - 16)

            drawIcon g weatherIcon (RectangleF(float32 divX + 12.0f, 16.0f, 34.0f, 34.0f)) Color.White
            use tempF = new Font("Segoe UI", 13.5f, FontStyle.Bold)
            use condF = new Font("Segoe UI", 8.5f)
            g.DrawString(tempText, tempF, Brushes.White, float32 divX + 52.0f, 12.0f)
            g.DrawString(condText, condF, db, float32 divX + 52.0f, 36.0f)
            drawIcon g Pin (RectangleF(float32 divX + 50.0f, 55.0f, 12.0f, 12.0f)) muted
            g.DrawString(locText, condF, db, float32 divX + 64.0f, 54.0f)

    let private makeLabel text size bold color =
        new Label(
            Text = text,
            AutoSize = true,
            ForeColor = color,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", size, if bold then FontStyle.Bold else FontStyle.Regular)
        )

    type private PhotoPreviewControl() as this =
        inherit Control()
        let mutable photoPath: string option = None

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer
                ||| ControlStyles.SupportsTransparentBackColor,
                true
            )

            this.BackColor <- Color.Transparent
            this.Size <- Size(44, 44)

        member _.PhotoPath
            with get () = photoPath
            and set (v) =
                photoPath <- v
                this.Invalidate()

        override _.OnPaint e =
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias

            let rect =
                RectangleF(2.0f, 2.0f, float32 this.Width - 4.0f, float32 this.Height - 4.0f)

            match getCachedPhoto photoPath with
            | Some bmp ->
                use gp = new GraphicsPath()
                gp.AddEllipse(rect)
                let st = g.Save()
                g.SetClip(gp)
                g.DrawImage(bmp, rect)
                g.Restore(st)
                use pen = new Pen(Color.FromArgb(140, 255, 255, 255), 1.5f)
                g.DrawEllipse(pen, rect)
            | None ->
                use br = new SolidBrush(Color.FromArgb(55, 255, 255, 255))
                g.FillEllipse(br, rect)

                drawIcon
                    g
                    User
                    (RectangleF(
                        rect.X + rect.Width * 0.25f,
                        rect.Y + rect.Height * 0.25f,
                        rect.Width * 0.50f,
                        rect.Height * 0.50f
                    ))
                    muted

    let private validationMessage =
        function
        | EmptyName -> "Name is required."
        | InvalidName -> "Name must be 2-80 letters (Arabic or English) without special symbols."
        | InvalidPhone -> "Use a valid phone number, e.g. 01012345678, +201012345678, or an international number like +14155550123."
        | InvalidEmail -> "Email format is invalid."
        | DuplicatePhone -> "This phone number already belongs to another contact."
        | NotFound -> "Contact not found."

    let private showContactDialog owner (book: Map<int, Contact>) (existing: Contact option) (accentColor: Color) =
        use dlg =
            new Form(
                Text = (if existing.IsSome then "Edit Contact" else "Add Contact"),
                StartPosition = FormStartPosition.CenterParent,
                Size = Size(480, 440),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(26, 23, 48),
                ForeColor = Color.White
            )

        let panel =
            new TableLayoutPanel(
                Dock = DockStyle.Fill,
                Padding = Padding(24),
                ColumnCount = 2,
                RowCount = 6,
                BackColor = Color.Transparent
            )

        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26.0f)) |> ignore
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 74.0f)) |> ignore

        for _ in 0..5 do
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 16.66f)) |> ignore

        dlg.Controls.Add panel

        let nameBox =
            new TextBox(
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 11.0f),
                BackColor = Color.FromArgb(46, 42, 74),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            )

        let phoneBox =
            new TextBox(
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 11.0f),
                BackColor = Color.FromArgb(46, 42, 74),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            )

        let emailBox =
            new TextBox(
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 11.0f),
                BackColor = Color.FromArgb(46, 42, 74),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            )

        let mutable photo = existing |> Option.bind (fun c -> c.PhotoPath)

        let photoLabel =
            new Label(
                Text =
                    (match photo with
                     | Some p -> Path.GetFileName p
                     | None -> "No photo selected"),
                AutoSize = true,
                ForeColor = muted,
                BackColor = Color.Transparent,
                Padding = Padding(4, 9, 0, 0)
            )

        match existing with
        | Some c ->
            nameBox.Text <- c.Name
            phoneBox.Text <- c.Phone
            emailBox.Text <- c.Email
        | None -> ()

        let addRow row title (control: Control) =
            let l = makeLabel title 10.0f true muted
            l.Dock <- DockStyle.Fill
            l.TextAlign <- ContentAlignment.MiddleLeft
            panel.Controls.Add(l, 0, row)
            panel.Controls.Add(control, 1, row)

        addRow 0 "Name" nameBox
        addRow 1 "Phone" phoneBox
        addRow 2 "Email" emailBox

        let photoPanel =
            new FlowLayoutPanel(Dock = DockStyle.Fill, BackColor = Color.Transparent, WrapContents = false)

        let choose = new GlassButton("Choose", accentColor, None, true, 9)
        choose.Width <- 88
        choose.Height <- 34
        let remove = new GlassButton("Remove", Color.FromArgb(75, 70, 102), None, false, 9)
        remove.Width <- 82
        remove.Height <- 34

        let photoPreview =
            new PhotoPreviewControl(PhotoPath = photo, Margin = Padding(0, 0, 8, 0))

        photoPanel.Controls.AddRange [| photoPreview; choose; remove; photoLabel |]
        addRow 3 "Photo" photoPanel

        choose.Click.Add(fun _ ->
            use ofd = new OpenFileDialog(Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp")

            if ofd.ShowDialog(dlg) = DialogResult.OK then
                if isValidImageFile ofd.FileName then
                    photo <- Some ofd.FileName
                    photoPreview.PhotoPath <- photo
                    photoLabel.Text <- Path.GetFileName(ofd.FileName)
                else
                    MessageBox.Show(
                        dlg,
                        "Selected file is not a valid or readable image.",
                        "Photo error",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    )
                    |> ignore)

        remove.Click.Add(fun _ ->
            photo <- None
            photoPreview.PhotoPath <- None
            photoLabel.Text <- "No photo selected")

        let errorLabel =
            new Label(
                Dock = DockStyle.Fill,
                ForeColor = Color.Salmon,
                BackColor = Color.Transparent,
                AutoSize = false,
                Font = new Font("Segoe UI", 9.5f)
            )

        panel.Controls.Add(errorLabel, 0, 4)
        panel.SetColumnSpan(errorLabel, 2)
        let mutable hasEdited = false

        let runLiveValidation () =
            let existingId = existing |> Option.map (fun c -> c.Id)

            match validate book existingId nameBox.Text phoneBox.Text emailBox.Text with
            | Error err ->
                errorLabel.Text <- validationMessage err
                false
            | Ok() ->
                errorLabel.Text <- ""
                true

        for tb in [ nameBox; phoneBox; emailBox ] do
            tb.TextChanged.Add(fun _ ->
                if hasEdited then
                    runLiveValidation () |> ignore)

        let buttons =
            new FlowLayoutPanel(
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Color.Transparent
            )

        let save = new GlassButton("Save", accentColor, None, true, 10)
        save.Width <- 104
        save.Height <- 38
        let cancel = new GlassButton("Cancel", Color.FromArgb(75, 70, 102), None, false, 10)
        cancel.Width <- 100
        cancel.Height <- 38
        buttons.Controls.AddRange [| save; cancel |]
        panel.Controls.Add(buttons, 0, 5)
        panel.SetColumnSpan(buttons, 2)
        let mutable result: (string * string * string * string option) option = None

        let trySave () =
            hasEdited <- true

            if runLiveValidation () then
                let photoRes =
                    match photo with
                    | Some p ->
                        match copyImageToAppData p with
                        | Ok stored -> Ok(Some stored)
                        | Error msg -> Error msg
                    | None -> Ok None

                match photoRes with
                | Error msg -> errorLabel.Text <- msg
                | Ok storedPhoto ->
                    result <- Some(nameBox.Text, phoneBox.Text, emailBox.Text, storedPhoto)
                    dlg.DialogResult <- DialogResult.OK
                    dlg.Close()

        save.Click.Add(fun _ -> trySave ())

        cancel.Click.Add(fun _ ->
            dlg.DialogResult <- DialogResult.Cancel
            dlg.Close())

        dlg.KeyPreview <- true

        dlg.KeyDown.Add(fun e ->
            if e.KeyCode = Keys.Enter then
                e.SuppressKeyPress <- true
                trySave ()
            elif e.KeyCode = Keys.Escape then
                dlg.DialogResult <- DialogResult.Cancel
                dlg.Close())

        if dlg.ShowDialog(owner) = DialogResult.OK then
            result
        else
            None

    let private dynamicAssetForHour (hour: int) =
        if hour >= 5 && hour < 12 then "morning.jpg"
        elif hour >= 12 && hour < 17 then "afternoon.jpg"
        elif hour >= 17 && hour < 20 then "sunset.jpg"
        else "night.jpg"

    let private resolveBackgroundPath (settings: AppSettings) =
        match settings.BackgroundPath with
        | Some p when not (String.IsNullOrWhiteSpace p) && File.Exists p -> Some p
        | _ ->
            let fileName =
                match settings.Theme with
                | Light -> "morning.jpg"
                | Dark -> "night.jpg"
                | Sunset -> dynamicAssetForHour DateTime.Now.Hour

            let candidates =
                [
                    Path.Combine(AppContext.BaseDirectory, "assets", fileName)
                    Path.Combine(Directory.GetCurrentDirectory(), "assets", fileName)
                    Path.Combine(AppContext.BaseDirectory, "assets", "sunset.jpg")
                    Path.Combine(Directory.GetCurrentDirectory(), "assets", "sunset.jpg")
                ]

            candidates |> List.tryFind File.Exists

    let private mapWeatherCode code =
        match code with
        | 0 -> "Clear Sky", ClearSky
        | 1
        | 2
        | 3 -> "Partly Cloudy", SunCloud
        | 45
        | 48 -> "Foggy", SunCloud
        | 51
        | 53
        | 55
        | 61
        | 63
        | 65
        | 80
        | 81
        | 82
        | 95
        | 96
        | 99 -> "Rainy", Rain
        | _ -> "Partly Cloudy", SunCloud

    [<STAThread>]
    [<EntryPoint>]
    let main _ =
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(false)
        let contactsLoadResult = tryLoadContacts ()
        let settingsLoadResult = tryLoadSettings ()

        let mutable book =
            match contactsLoadResult with
            | Ok m -> m
            | Error _ -> Map.empty

        let mutable settings =
            match settingsLoadResult with
            | Ok s -> s
            | Error _ -> Defaults.settings

        let mutable startupErrors =
            [
                match contactsLoadResult with
                | Error msg -> yield msg
                | Ok _ -> ()
                match settingsLoadResult with
                | Error msg -> yield msg
                | Ok _ -> ()
            ]

        let mutable selected: int option = None
        let mutable activeSearchBox: TextBox option = None
        let mutable activeTable: ContactsTableControl option = None

        let form =
            new GlassForm(
                Text = "Contact Management System",
                ClientSize = Size(1240, 760),
                StartPosition = FormStartPosition.CenterScreen,
                BackColor = navy,
                FormBorderStyle = FormBorderStyle.Sizable,
                MinimumSize = Size(1180, 700),
                KeyPreview = true,
                Opacity = 0.0
            )

        form.Font <- new Font("Segoe UI", 9.5f)

        let mutable cachedBg: Bitmap option = None
        let mutable cachedBgSize = Size.Empty
        let mutable cachedBgPath: string option = None

        let rebuildBg () =
            let sz = form.ClientSize
            let pathOpt = resolveBackgroundPath settings

            if
                sz.Width > 0
                && sz.Height > 0
                && (cachedBg.IsNone || cachedBgSize <> sz || cachedBgPath <> pathOpt)
            then
                cachedBg |> Option.iter (fun b -> b.Dispose())
                cachedBg <- None
                cachedBgSize <- sz
                cachedBgPath <- pathOpt

                match pathOpt with
                | Some path ->
                    try
                        use fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                        use src = Image.FromStream(fs)
                        let bmp = new Bitmap(sz.Width, sz.Height)
                        use g = Graphics.FromImage(bmp)
                        g.InterpolationMode <- InterpolationMode.HighQualityBicubic

                        let scale =
                            max (float32 sz.Width / float32 src.Width) (float32 sz.Height / float32 src.Height)

                        let dw = float32 src.Width * scale
                        let dh = float32 src.Height * scale
                        let dx = (float32 sz.Width - dw) / 2.0f
                        let dy = (float32 sz.Height - dh) / 2.0f
                        g.DrawImage(src, dx, dy, dw, dh)
                        use overlay = new SolidBrush(Color.FromArgb(45, 16, 12, 34))
                        g.FillRectangle(overlay, 0, 0, sz.Width, sz.Height)
                        cachedBg <- Some bmp
                    with _ ->
                        ()
                | None -> ()

        form.Resize.Add(fun _ ->
            rebuildBg ()
            form.Invalidate())

        form.FormClosed.Add(fun _ ->
            cachedBg |> Option.iter (fun b -> b.Dispose())

            for kv in photoCache do
                kv.Value.Dispose()

            photoCache.Clear())

        form.Paint.Add(fun e ->
            rebuildBg ()
            let rect = form.ClientRectangle

            match cachedBg with
            | Some bmp -> e.Graphics.DrawImageUnscaled(bmp, 0, 0)
            | None ->
                use brush =
                    new LinearGradientBrush(rect, Color.FromArgb(24, 19, 54), Color.FromArgb(104, 46, 88), 35.0f)

                e.Graphics.FillRectangle(brush, rect))

        let root =
            new DoubleBufferedTableLayoutPanel(Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1)

        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200.0f)) |> ignore
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100.0f)) |> ignore
        form.Controls.Add root

        let sidebar = new DoubleBufferedPanel(Dock = DockStyle.Fill, Padding = Padding(14))

        sidebar.Paint.Add(fun e ->
            let g = e.Graphics
            g.SmoothingMode <- SmoothingMode.AntiAlias
            use br = new SolidBrush(Color.FromArgb(205, 16, 15, 36))
            g.FillRectangle(br, sidebar.ClientRectangle)
            use borderPen = new Pen(Color.FromArgb(38, 255, 255, 255), 1.0f)
            g.DrawLine(borderPen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height)

            let accent = parseColorHex settings.Accent defaultPurple

            let badgeRect =
                RectangleF(float32 sidebar.Width / 2.0f - 28.0f, 26.0f, 56.0f, 56.0f)

            let c2 =
                Color.FromArgb(255, max 0 (int accent.R - 35), max 0 (int accent.G - 25), min 255 (int accent.B + 15))

            use badgeBr = new LinearGradientBrush(badgeRect, accent, c2, 45.0f)
            g.FillEllipse(badgeBr, badgeRect)
            drawIcon g People (RectangleF(badgeRect.X + 13.0f, badgeRect.Y + 13.0f, 30.0f, 30.0f)) Color.White

            let baseY = float32 sidebar.Height - 150.0f

            for k in 0..2 do
                use wp = new Pen(Color.FromArgb(70 - k * 18, accent), 2.0f)
                let off = float32 k * 12.0f

                g.DrawBezier(
                    wp,
                    PointF(10.0f, baseY + 60.0f + off),
                    PointF(float32 sidebar.Width * 0.35f, baseY - 10.0f + off),
                    PointF(float32 sidebar.Width * 0.6f, baseY + 100.0f + off),
                    PointF(float32 sidebar.Width - 10.0f, baseY + 20.0f + off)
                )

            use verFont = new Font("Segoe UI", 8.5f)
            use verBr = new SolidBrush(muted)
            drawIcon g Info (RectangleF(46.0f, float32 sidebar.Height - 36.0f, 13.0f, 13.0f)) muted
            g.DrawString("v1.0.0", verFont, verBr, 64.0f, float32 sidebar.Height - 37.0f))

        root.Controls.Add(sidebar, 0, 0)

        let brand =
            new Label(
                Text = "Contact" + Environment.NewLine + "Manager",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = Point(8, 88),
                Size = Size(184, 66),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 16.0f, FontStyle.Bold)
            )

        sidebar.Controls.Add brand

        let nav =
            new DoubleBufferedFlowLayoutPanel(
                Location = Point(14, 170),
                Size = Size(172, 290),
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false
            )

        sidebar.Controls.Add nav

        let content =
            new DoubleBufferedPanel(Dock = DockStyle.Fill, Padding = Padding(24, 18, 24, 18))

        root.Controls.Add(content, 1, 0)

        let header = new DoubleBufferedPanel(Dock = DockStyle.Top, Height = 96)
        let body = new DoubleBufferedPanel(Dock = DockStyle.Fill)
        let overlay = new PageTransitionOverlay()

        overlay.SetBackgroundProvider(fun () ->
            rebuildBg ()

            let pt =
                if form.IsHandleCreated && body.IsHandleCreated then
                    form.PointToClient(body.PointToScreen(Point.Empty))
                else
                    Point.Empty

            cachedBg, pt, form.ClientSize)

        content.Controls.Add overlay
        content.Controls.Add body
        content.Controls.Add header
        body.BringToFront()

        let pageTitle = makeLabel "Contacts" 24.0f true Color.White
        pageTitle.Location <- Point(2, 6)
        header.Controls.Add pageTitle
        let subtitle = makeLabel "Manage your contacts easily" 10.5f false muted
        subtitle.Location <- Point(4, 52)
        header.Controls.Add subtitle

        let clockCard = new ClockWeatherCard()
        clockCard.Dock <- DockStyle.Right
        clockCard.Margin <- Padding(0, 6, 0, 6)
        header.Controls.Add clockCard

        let clockTimer = new Timer(Interval = 1000)

        clockTimer.Tick.Add(fun _ ->
            clockCard.Invalidate()

            if settings.BackgroundPath.IsNone && resolveBackgroundPath settings <> cachedBgPath then
                rebuildBg ()
                form.Invalidate())

        clockTimer.Start()

        let weatherCts = new CancellationTokenSource()

        let fetchWeatherAsync () =
            let token = weatherCts.Token

            Task.Run(
                (fun () ->
                    try
                        let url =
                            "https://api.open-meteo.com/v1/forecast?latitude=30.0444&longitude=31.2357&current=temperature_2m,weather_code"

                        let json = http.GetStringAsync(url, token).Result
                        use doc = JsonDocument.Parse(json)
                        let cur = doc.RootElement.GetProperty("current")
                        let temp = int (Math.Round(cur.GetProperty("temperature_2m").GetDouble()))
                        let code = cur.GetProperty("weather_code").GetInt32()
                        let cond, icon = mapWeatherCode code

                        if not token.IsCancellationRequested && not form.IsDisposed && form.IsHandleCreated then
                            form.BeginInvoke(
                                Action(fun () -> clockCard.SetWeather(sprintf "%d°C" temp, cond, "Cairo, EG", icon))
                            )
                            |> ignore
                    with _ ->
                        ()),
                token
            )
            |> ignore

        let mutable currentPage = Contacts
        let mutable animControls: (bool -> unit) list = []
        let mutable animCheckers: (unit -> bool) list = []

        let animTimer = new Timer(Interval = 16)

        animTimer.Tick.Add(fun _ ->
            let enabled = settings.AnimationsEnabled
            overlay.StepAnimation(enabled)

            for step in animControls do
                step enabled

            let stillGoing =
                overlay.IsAnimating || (animCheckers |> List.exists (fun f -> f ()))

            if not stillGoing then
                animTimer.Stop())

        let wakeAnim () =
            if not animTimer.Enabled then
                animTimer.Start()

        let clearBody () =
            animControls <- []
            animCheckers <- []
            activeSearchBox <- None
            activeTable <- None
            body.Controls.Clear()

        let persist () =
            match saveContacts book with
            | Ok() -> ()
            | Error msg -> MessageBox.Show(form, msg, "Save error") |> ignore

        let doExportCsv () =
            use sfd = new SaveFileDialog(Filter = "CSV files|*.csv", FileName = "contacts.csv")

            if sfd.ShowDialog(form) = DialogResult.OK then
                match tryExportCsv sfd.FileName (all book) with
                | Ok() -> MessageBox.Show(form, "Contacts exported successfully.", "Export CSV") |> ignore
                | Error msg ->
                    MessageBox.Show(form, msg, "Export error", MessageBoxButtons.OK, MessageBoxIcon.Error)
                    |> ignore

        let doImportCsv () =
            use ofd = new OpenFileDialog(Filter = "CSV files|*.csv")

            if ofd.ShowDialog(form) = DialogResult.OK then
                match tryImportCsv ofd.FileName with
                | Error msg ->
                    MessageBox.Show(form, msg, "Import error", MessageBoxButtons.OK, MessageBoxIcon.Error)
                    |> ignore
                | Ok(imported, warnings) ->
                    let mutable addedCount = 0
                    let mutable skippedCount = warnings.Length

                    for c in imported do
                        match addWithTimestamp c.CreatedAt book c.Name c.Phone c.Email c.PhotoPath with
                        | Ok(next, _) ->
                            book <- next
                            addedCount <- addedCount + 1
                        | Error _ -> skippedCount <- skippedCount + 1

                    persist ()

                    let summary =
                        if skippedCount > 0 then
                            sprintf "Imported %d contact(s). Skipped %d invalid or duplicate row(s)." addedCount skippedCount
                        else
                            sprintf "Imported %d new contact(s)." addedCount

                    MessageBox.Show(form, summary, "Import CSV") |> ignore

        let mutable renderPage: (Page -> unit) = ignore

        let applyTheme (t: Theme) =
            settings <- { settings with Theme = t }
            saveSettings settings |> ignore
            clockCard.Theme <- t
            rebuildBg ()
            form.Invalidate()
            renderPage currentPage

        let renderContacts () =
            clearBody ()
            let accent = parseColorHex settings.Accent defaultPurple
            let theme = settings.Theme
            clockCard.Theme <- theme

            let middle =
                new DoubleBufferedTableLayoutPanel(Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1)

            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64.0f)) |> ignore
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36.0f)) |> ignore
            middle.RowStyles.Add(new RowStyle(SizeType.Percent, 100.0f)) |> ignore

            let statsGrid =
                new DoubleBufferedTableLayoutPanel(
                    Dock = DockStyle.Top,
                    Height = 112,
                    ColumnCount = 4,
                    RowCount = 1,
                    Padding = Padding(0, 0, 0, 12)
                )

            for _ in 0..3 do
                statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25.0f)) |> ignore

            statsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100.0f)) |> ignore

            let bottomBar = new DoubleBufferedPanel(Dock = DockStyle.Bottom, Height = 92)

            body.Controls.Add middle
            body.Controls.Add bottomBar
            body.Controls.Add statsGrid
            middle.BringToFront()

            // Search box (lives inside the contacts card header)
            let searchWrap = new DoubleBufferedPanel(Size = Size(260, 38))

            searchWrap.Paint.Add(fun e ->
                let g = e.Graphics
                g.SmoothingMode <- SmoothingMode.AntiAlias
                drawGlassCard g (Rectangle(1, 1, searchWrap.Width - 3, searchWrap.Height - 3)) 19 theme
                drawIcon g Search (RectangleF(14.0f, 11.0f, 15.0f, 15.0f)) muted)

            let search =
                new TextBox(
                    Location = Point(38, 10),
                    Width = 210,
                    Font = new Font("Segoe UI", 10.0f),
                    BackColor = Color.FromArgb(40, 36, 74),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.None
                )

            search.PlaceholderText <- "Search by name, phone, or email..."
            search.Anchor <- AnchorStyles.Top ||| AnchorStyles.Left ||| AnchorStyles.Right
            searchWrap.Controls.Add search
            activeSearchBox <- Some search

            let searchMode = new GlassSelectControl([| "All fields"; "Name"; "Phone" |], Width = 108, Height = 38, Theme = theme, Accent = accent)
            searchMode.MouseEnter.Add(fun _ -> wakeAnim())
            searchMode.MouseLeave.Add(fun _ -> wakeAnim())

            let currentMode () =
                match searchMode.SelectedIndex with
                | 1 -> ByName
                | 2 -> ByPhone
                | _ -> AllFields

            let table =
                new ContactsTableControl(Dock = DockStyle.Fill, Margin = Padding(0, 0, 8, 0))

            table.Accent <- accent
            table.Theme <- theme
            table.SetHeaderControls(searchWrap, searchMode)
            activeTable <- Some table

            let detailCard =
                new DetailCardControl(Dock = DockStyle.Fill, Margin = Padding(8, 0, 0, 0))

            detailCard.Accent <- accent
            detailCard.Theme <- theme
            middle.Controls.Add(table, 0, 0)
            middle.Controls.Add(detailCard, 1, 0)

            let sTotal =
                new StatCardControl(
                    "Total Contacts",
                    People,
                    Color.FromArgb(66, 116, 245),
                    Dock = DockStyle.Fill,
                    Margin = Padding(0, 0, 10, 0),
                    Theme = theme
                )

            let sEmail =
                new StatCardControl(
                    "With Email",
                    Mail,
                    Color.FromArgb(20, 158, 168),
                    Dock = DockStyle.Fill,
                    Margin = Padding(5, 0, 10, 0),
                    Theme = theme
                )

            let sPhone =
                new StatCardControl(
                    "With Phone",
                    Phone,
                    Color.FromArgb(37, 184, 123),
                    Dock = DockStyle.Fill,
                    Margin = Padding(5, 0, 10, 0),
                    Theme = theme
                )

            let sWeek =
                new StatCardControl(
                    "This Week",
                    CalendarIcon,
                    Color.FromArgb(242, 153, 74),
                    Dock = DockStyle.Fill,
                    Margin = Padding(5, 0, 0, 0),
                    Theme = theme
                )

            statsGrid.Controls.Add(sTotal, 0, 0)
            statsGrid.Controls.Add(sEmail, 1, 0)
            statsGrid.Controls.Add(sPhone, 2, 0)
            statsGrid.Controls.Add(sWeek, 3, 0)

            // Bottom bar: actions card + theme card
            let themeW = 310

            bottomBar.Paint.Add(fun e ->
                let g = e.Graphics
                g.SmoothingMode <- SmoothingMode.AntiAlias
                g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
                drawGlassCard g (Rectangle(1, 8, bottomBar.Width - themeW - 14, 76)) 16 theme
                drawGlassCard g (Rectangle(bottomBar.Width - themeW, 8, themeW - 2, 76)) 16 theme
                use f = new Font("Segoe UI", 10.0f, FontStyle.Bold)
                g.DrawString("Theme:", f, Brushes.White, float32 (bottomBar.Width - themeW) + 16.0f, 36.0f))

            let addBtn = new GlassButton("Add Contact", accent, Some Plus, true, 12)
            addBtn.Size <- Size(132, 42)

            let editBtn =
                new GlassButton("Edit", Color.FromArgb(46, 255, 255, 255), Some Edit, false, 12)

            editBtn.Size <- Size(84, 42)

            let delBtn =
                new GlassButton("Delete", Color.FromArgb(70, 210, 60, 80), Some Trash, false, 12)

            delBtn.Size <- Size(96, 42)

            let expBtn =
                new GlassButton("Export CSV", Color.FromArgb(46, 255, 255, 255), Some DownloadIcon, false, 12)

            expBtn.Size <- Size(118, 42)

            let impBtn =
                new GlassButton("Import CSV", Color.FromArgb(46, 255, 255, 255), Some UploadIcon, false, 12)

            impBtn.Size <- Size(118, 42)

            let themeSwitch = new ThemeSwitch()
            themeSwitch.Accent <- accent
            themeSwitch.Current <- theme

            let barButtons = [ addBtn; editBtn; delBtn; expBtn; impBtn ]

            for b in barButtons do
                bottomBar.Controls.Add b

            bottomBar.Controls.Add themeSwitch

            let layoutBottom () =
                let mutable x = 16

                for b in barButtons do
                    b.Location <- Point(x, 25)
                    x <- x + b.Width + 8

                themeSwitch.Bounds <- Rectangle(bottomBar.Width - themeW + 72, 26, 222, 40)

            layoutBottom ()
            bottomBar.Resize.Add(fun _ -> layoutBottom ())

            let buttons = barButtons

            animControls <-
                [ for b in buttons -> fun en -> b.StepAnimation(en) ]
                @ [
                    (fun en -> searchMode.StepAnimation(en))
                    (fun en -> table.StepAnimation(en))
                    (fun en -> detailCard.StepAnimation(en))
                    (fun en ->
                        sTotal.StepAnimation(en)
                        sEmail.StepAnimation(en)
                        sPhone.StepAnimation(en)
                        sWeek.StepAnimation(en))
                ]

            animCheckers <-
                [
                    fun () -> buttons |> List.exists (fun b -> b.IsAnimating)
                    fun () ->
                        searchMode.IsAnimating
                        || table.IsAnimating
                        || detailCard.IsAnimating
                        || sTotal.IsAnimating
                        || sEmail.IsAnimating
                        || sPhone.IsAnimating
                        || sWeek.IsAnimating
                ]

            for b in buttons do
                b.MouseEnter.Add(fun _ -> wakeAnim ())
                b.MouseLeave.Add(fun _ -> wakeAnim ())

            detailCard.EditButton.MouseEnter.Add(fun _ -> wakeAnim ())
            detailCard.EditButton.MouseLeave.Add(fun _ -> wakeAnim ())

            let updateDetails () =
                let cOpt = selected |> Option.bind (fun id -> Map.tryFind id book)
                detailCard.SetContact(cOpt, settings.AnimationsEnabled)
                wakeAnim ()

            let updateStats () =
                let t, e, p, w = stats book
                sTotal.SetValue(t, settings.AnimationsEnabled)
                sEmail.SetValue(e, settings.AnimationsEnabled)
                sPhone.SetValue(p, settings.AnimationsEnabled)
                sWeek.SetValue(w, settings.AnimationsEnabled)
                wakeAnim ()

            let refreshContacts (animateRows: bool) =
                let items = ContactService.searchBy (currentMode ()) book search.Text

                if selected.IsSome && not (items |> List.exists (fun c -> Some c.Id = selected)) then
                    selected <- items |> List.tryHead |> Option.map (fun c -> c.Id)
                elif selected.IsNone then
                    selected <- items |> List.tryHead |> Option.map (fun c -> c.Id)

                table.SelectedId <- selected
                table.SetData(items, animateRows && settings.AnimationsEnabled)
                updateDetails ()
                updateStats ()
                wakeAnim ()

            search.TextChanged.Add(fun _ -> refreshContacts false)

            searchMode.SelectedIndexChanged.Add(fun _ ->
                search.PlaceholderText <-
                    (match currentMode () with
                     | ByName -> "Search by name..."
                     | ByPhone -> "Search by phone number..."
                     | AllFields -> "Search by name, phone, or email...")

                refreshContacts false)

            table.SelectionChanged.Add(fun idOpt ->
                selected <- idOpt
                updateDetails ())

            let openAdd () =
                match showContactDialog form book None accent with
                | Some(n, p, e, photo) ->
                    match add book n p e photo with
                    | Ok(next, created) ->
                        book <- next
                        selected <- Some created.Id
                        persist ()
                        refreshContacts true
                    | Error er -> MessageBox.Show(form, validationMessage er, "Validation") |> ignore
                | None -> ()

            let openEdit () =
                match selected |> Option.bind (fun id -> Map.tryFind id book) with
                | None ->
                    MessageBox.Show(
                        form,
                        "Select a contact first.",
                        "Edit Contact",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    )
                    |> ignore
                | Some c ->
                    match showContactDialog form book (Some c) accent with
                    | Some(n, p, e, photo) ->
                        match update book c.Id n p e photo with
                        | Ok(next, updated) ->
                            book <- next
                            selected <- Some updated.Id
                            persist ()

                            if c.PhotoPath <> updated.PhotoPath then
                                deleteUnusedImage c.PhotoPath next

                            refreshContacts false
                        | Error er -> MessageBox.Show(form, validationMessage er, "Validation") |> ignore
                    | None -> ()

            let deleteSelected () =
                match selected with
                | None ->
                    MessageBox.Show(
                        form,
                        "Select a contact first.",
                        "Delete Contact",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    )
                    |> ignore
                | Some id ->
                    if
                        MessageBox.Show(
                            form,
                            "Delete this contact?",
                            "Confirm",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning
                        )
                            =
                            DialogResult.Yes
                    then
                        let oldPhoto = Map.tryFind id book |> Option.bind (fun c -> c.PhotoPath)

                        match delete book id with
                        | Ok next ->
                            book <- next
                            selected <- None
                            persist ()
                            deleteUnusedImage oldPhoto next
                            refreshContacts true
                        | Error _ -> ()

            addBtn.Click.Add(fun _ -> openAdd ())
            editBtn.Click.Add(fun _ -> openEdit ())
            delBtn.Click.Add(fun _ -> deleteSelected ())

            expBtn.Click.Add(fun _ -> doExportCsv ())

            impBtn.Click.Add(fun _ ->
                doImportCsv ()
                refreshContacts true)

            themeSwitch.ThemeChanged.Add(fun t -> applyTheme t)
            table.RowDoubleClicked.Add(fun _ -> openEdit ())
            detailCard.EditButton.Click.Add(fun _ -> openEdit ())

            refreshContacts true

        let renderAdd () =
            clearBody ()
            let accent = parseColorHex settings.Accent defaultPurple
            let theme = settings.Theme

            let cardPanel =
                new DoubleBufferedPanel(Location = Point(0, 6), Size = Size(600, 440))

            cardPanel.Paint.Add(fun e ->
                e.Graphics.SmoothingMode <- SmoothingMode.AntiAlias
                drawGlassCard e.Graphics (Rectangle(1, 1, cardPanel.Width - 3, cardPanel.Height - 3)) 16 theme)

            body.Controls.Add cardPanel

            let grid =
                new DoubleBufferedTableLayoutPanel(
                    Dock = DockStyle.Fill,
                    Padding = Padding(28),
                    ColumnCount = 2,
                    RowCount = 6
                )

            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25.0f)) |> ignore
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 75.0f)) |> ignore

            for _ in 0..5 do
                grid.RowStyles.Add(new RowStyle(SizeType.Percent, 16.66f)) |> ignore

            cardPanel.Controls.Add grid

            let nameBox =
                new TextBox(
                    Dock = DockStyle.Fill,
                    Font = new Font("Segoe UI", 11.0f),
                    BackColor = Color.FromArgb(46, 42, 74),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle
                )

            let phoneBox =
                new TextBox(
                    Dock = DockStyle.Fill,
                    Font = new Font("Segoe UI", 11.0f),
                    BackColor = Color.FromArgb(46, 42, 74),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle
                )

            let emailBox =
                new TextBox(
                    Dock = DockStyle.Fill,
                    Font = new Font("Segoe UI", 11.0f),
                    BackColor = Color.FromArgb(46, 42, 74),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle
                )

            let mutable photo: string option = None
            let photoLabel = makeLabel "No photo selected" 9.5f false muted
            photoLabel.Padding <- Padding(6, 8, 0, 0)

            let addRow r title (c: Control) =
                let l = makeLabel title 10.5f true muted
                l.Dock <- DockStyle.Fill
                l.TextAlign <- ContentAlignment.MiddleLeft
                grid.Controls.Add(l, 0, r)
                grid.Controls.Add(c, 1, r)

            addRow 0 "Name" nameBox
            addRow 1 "Phone" phoneBox
            addRow 2 "Email" emailBox

            let photoFlow =
                new DoubleBufferedFlowLayoutPanel(Dock = DockStyle.Fill, WrapContents = false)

            let photoPreview = new PhotoPreviewControl(Margin = Padding(0, 0, 8, 0))
            let choose = new GlassButton("Choose Photo", accent, None, true, 9)
            choose.Width <- 118
            choose.Height <- 34
            let remove = new GlassButton("Remove", Color.FromArgb(75, 70, 102), None, false, 9)
            remove.Width <- 86
            remove.Height <- 34
            photoFlow.Controls.AddRange [| photoPreview; choose; remove; photoLabel |]
            addRow 3 "Photo" photoFlow

            choose.Click.Add(fun _ ->
                use ofd = new OpenFileDialog(Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp")

                if ofd.ShowDialog(form) = DialogResult.OK then
                    if isValidImageFile ofd.FileName then
                        photo <- Some ofd.FileName
                        photoPreview.PhotoPath <- photo
                        photoLabel.Text <- Path.GetFileName(ofd.FileName)
                    else
                        MessageBox.Show(
                            form,
                            "Selected file is not a valid or readable image.",
                            "Photo error",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning
                        )
                        |> ignore)

            remove.Click.Add(fun _ ->
                photo <- None
                photoPreview.PhotoPath <- None
                photoLabel.Text <- "No photo selected")

            let errorLabel =
                new Label(
                    Dock = DockStyle.Fill,
                    ForeColor = Color.Salmon,
                    BackColor = Color.Transparent,
                    AutoSize = false,
                    Font = new Font("Segoe UI", 9.5f)
                )

            grid.Controls.Add(errorLabel, 0, 4)
            grid.SetColumnSpan(errorLabel, 2)

            let mutable hasEdited = false

            let runLiveValidation () =
                match validate book None nameBox.Text phoneBox.Text emailBox.Text with
                | Error er ->
                    errorLabel.Text <- validationMessage er
                    false
                | Ok() ->
                    errorLabel.Text <- ""
                    true

            for tb in [ nameBox; phoneBox; emailBox ] do
                tb.TextChanged.Add(fun _ ->
                    if hasEdited then
                        runLiveValidation () |> ignore)

            let btns =
                new DoubleBufferedFlowLayoutPanel(Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft)

            let save = new GlassButton("Save Contact", accent, Some Plus, true, 10)
            save.Width <- 140
            save.Height <- 38
            let cancel = new GlassButton("Cancel", Color.FromArgb(75, 70, 102), None, false, 10)
            cancel.Width <- 100
            cancel.Height <- 38
            btns.Controls.AddRange [| save; cancel |]
            grid.Controls.Add(btns, 0, 5)
            grid.SetColumnSpan(btns, 2)

            animControls <-
                [
                    fun en ->
                        choose.StepAnimation(en)
                        remove.StepAnimation(en)
                        save.StepAnimation(en)
                        cancel.StepAnimation(en)
                ]

            animCheckers <-
                [
                    fun () ->
                        choose.IsAnimating
                        || remove.IsAnimating
                        || save.IsAnimating
                        || cancel.IsAnimating
                ]

            for b in [ choose; remove; save; cancel ] do
                b.MouseEnter.Add(fun _ -> wakeAnim ())
                b.MouseLeave.Add(fun _ -> wakeAnim ())

            save.Click.Add(fun _ ->
                hasEdited <- true

                if runLiveValidation () then
                    let photoRes =
                        match photo with
                        | Some p ->
                            match copyImageToAppData p with
                            | Ok stored -> Ok(Some stored)
                            | Error msg -> Error msg
                        | None -> Ok None

                    match photoRes with
                    | Error msg -> errorLabel.Text <- msg
                    | Ok storedPhoto ->
                        match add book nameBox.Text phoneBox.Text emailBox.Text storedPhoto with
                        | Ok(next, created) ->
                            book <- next
                            selected <- Some created.Id
                            persist ()
                            renderPage Contacts
                        | Error er -> errorLabel.Text <- validationMessage er)

            cancel.Click.Add(fun _ -> renderPage Contacts)

        let renderStatistics () =
            clearBody ()
            let accent = parseColorHex settings.Accent defaultPurple
            let theme = settings.Theme
            let total, emails, phones, week = stats book

            let topStats =
                new DoubleBufferedTableLayoutPanel(Dock = DockStyle.Top, Height = 104, ColumnCount = 4, RowCount = 1)

            for _ in 0..3 do
                topStats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25.0f)) |> ignore

            let s1 =
                new StatCardControl(
                    "Total Contacts",
                    People,
                    Color.FromArgb(66, 116, 245),
                    Dock = DockStyle.Fill,
                    Margin = Padding(0, 0, 8, 0),
                    Theme = theme
                )

            let s2 =
                new StatCardControl(
                    "With Email",
                    Mail,
                    Color.FromArgb(20, 158, 168),
                    Dock = DockStyle.Fill,
                    Margin = Padding(6, 0, 8, 0),
                    Theme = theme
                )

            let s3 =
                new StatCardControl(
                    "With Phone",
                    Phone,
                    Color.FromArgb(37, 184, 123),
                    Dock = DockStyle.Fill,
                    Margin = Padding(6, 0, 8, 0),
                    Theme = theme
                )

            let s4 =
                new StatCardControl(
                    "This Week",
                    CalendarIcon,
                    Color.FromArgb(242, 153, 74),
                    Dock = DockStyle.Fill,
                    Margin = Padding(6, 0, 0, 0),
                    Theme = theme
                )

            topStats.Controls.Add(s1, 0, 0)
            topStats.Controls.Add(s2, 1, 0)
            topStats.Controls.Add(s3, 2, 0)
            topStats.Controls.Add(s4, 3, 0)
            s1.SetValue(total, settings.AnimationsEnabled)
            s2.SetValue(emails, settings.AnimationsEnabled)
            s3.SetValue(phones, settings.AnimationsEnabled)
            s4.SetValue(week, settings.AnimationsEnabled)

            let chartRow =
                new DoubleBufferedTableLayoutPanel(
                    Dock = DockStyle.Fill,
                    ColumnCount = 2,
                    RowCount = 1,
                    Padding = Padding(0, 14, 0, 0)
                )

            chartRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62.0f)) |> ignore
            chartRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38.0f)) |> ignore
            body.Controls.Add chartRow
            body.Controls.Add topStats
            chartRow.BringToFront()

            let mutable chartProgress = if settings.AnimationsEnabled then 0.0f else 1.0f

            let chartCard =
                new DoubleBufferedPanel(Dock = DockStyle.Fill, Margin = Padding(0, 0, 8, 0))

            chartCard.Paint.Add(fun e ->
                let g = e.Graphics
                g.SmoothingMode <- SmoothingMode.AntiAlias
                g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
                drawGlassCard g (Rectangle(1, 1, chartCard.Width - 3, chartCard.Height - 3)) 16 theme
                use tf = new Font("Segoe UI", 12.0f, FontStyle.Bold)
                g.DrawString("Contacts Added (Last 7 Days)", tf, Brushes.White, 20.0f, 16.0f)
                let daily = [| for i in 6..-1..0 -> DateTime.Now.Date.AddDays(float -i) |]
                let byDate = groupByDate book |> dict

                let counts =
                    daily
                    |> Array.map (fun d ->
                        match byDate.TryGetValue(d) with
                        | true, lst -> lst.Length
                        | false, _ -> 0)

                let maxV = max 1 (Array.max counts)
                let areaH = max 60 (chartCard.Height - 110)
                let slotW = max 40 ((chartCard.Width - 48) / 7)
                use lblBr = new SolidBrush(muted)
                let inv = 1.0f - chartProgress
                let ease = 1.0f - inv * inv * inv

                for i, day in daily |> Array.indexed do
                    let cnt = counts[i]
                    let fullH = max 6 (int (float areaH * float cnt / float maxV))
                    let barH = max 4 (int (float32 fullH * ease))
                    let bx = 24 + i * slotW + (slotW - 36) / 2
                    let by = 60 + areaH - barH
                    use bp = roundedPath (Rectangle(bx, by, 36, barH)) 8

                    let c2 =
                        Color.FromArgb(
                            240,
                            max 0 (int accent.R - 35),
                            max 0 (int accent.G - 25),
                            min 255 (int accent.B + 15)
                        )

                    use br = new LinearGradientBrush(Rectangle(bx, by, 36, barH), accent, c2, 90.0f)
                    g.FillPath(br, bp)

                    if cnt > 0 && ease > 0.5f then
                        let cs = string cnt
                        let sz = g.MeasureString(cs, form.Font)

                        g.DrawString(
                            cs,
                            form.Font,
                            Brushes.White,
                            float32 bx + (36.0f - sz.Width) / 2.0f,
                            float32 (by - 20)
                        )

                    let ds = day.ToString("dd/MM")
                    let dsz = g.MeasureString(ds, form.Font)
                    g.DrawString(ds, form.Font, lblBr, float32 bx + (36.0f - dsz.Width) / 2.0f, float32 (66 + areaH)))

            chartRow.Controls.Add(chartCard, 0, 0)

            let domainsCard =
                new DoubleBufferedPanel(Dock = DockStyle.Fill, Margin = Padding(8, 0, 0, 0))

            domainsCard.Paint.Add(fun e ->
                let g = e.Graphics
                g.SmoothingMode <- SmoothingMode.AntiAlias
                g.TextRenderingHint <- TextRenderingHint.ClearTypeGridFit
                drawGlassCard g (Rectangle(1, 1, domainsCard.Width - 3, domainsCard.Height - 3)) 16 theme
                use tf = new Font("Segoe UI", 12.0f, FontStyle.Bold)
                g.DrawString("Top Email Domains", tf, Brushes.White, 20.0f, 16.0f)
                let domains = topEmailDomains book 6

                if domains.IsEmpty then
                    use mb = new SolidBrush(muted)
                    g.DrawString("No email addresses yet.", form.Font, mb, 20.0f, 60.0f)
                else
                    let maxD = max 1 (domains |> List.map snd |> List.max)

                    for i, (dom, cnt) in domains |> List.indexed do
                        let y = 58 + i * 48
                        g.DrawString(dom, form.Font, Brushes.White, 20.0f, float32 y)
                        use cb = new SolidBrush(muted)
                        let cs = sprintf "%d" cnt
                        let csz = g.MeasureString(cs, form.Font)
                        g.DrawString(cs, form.Font, cb, float32 (domainsCard.Width - 22) - csz.Width, float32 y)
                        let barW = max 20 (domainsCard.Width - 40)
                        use track = roundedPath (Rectangle(20, y + 24, barW, 8)) 4
                        use trBr = new SolidBrush(Color.FromArgb(40, 255, 255, 255))
                        g.FillPath(trBr, track)
                        let fillW = max 10 (barW * cnt / maxD)
                        use fillP = roundedPath (Rectangle(20, y + 24, fillW, 8)) 4
                        use flBr = new SolidBrush(accent)
                        g.FillPath(flBr, fillP))

            chartRow.Controls.Add(domainsCard, 1, 0)

            animControls <-
                [
                    fun en ->
                        s1.StepAnimation(en)
                        s2.StepAnimation(en)
                        s3.StepAnimation(en)
                        s4.StepAnimation(en)

                        if not en then
                            if chartProgress <> 1.0f then
                                chartProgress <- 1.0f
                                chartCard.Invalidate()
                        elif chartProgress < 0.99f then
                            chartProgress <- min 1.0f (chartProgress + 0.06f)
                            chartCard.Invalidate()
                ]

            animCheckers <-
                [
                    fun () ->
                        chartProgress < 0.99f
                        || s1.IsAnimating
                        || s2.IsAnimating
                        || s3.IsAnimating
                        || s4.IsAnimating
                ]

            wakeAnim ()

        let renderSettings () =
            clearBody ()
            let accent = parseColorHex settings.Accent defaultPurple
            let theme = settings.Theme

            let cardPanel =
                new DoubleBufferedPanel(Location = Point(0, 6), Size = Size(720, 470))

            cardPanel.Paint.Add(fun e ->
                e.Graphics.SmoothingMode <- SmoothingMode.AntiAlias
                drawGlassCard e.Graphics (Rectangle(1, 1, cardPanel.Width - 3, cardPanel.Height - 3)) 16 theme)

            body.Controls.Add cardPanel

            let lblA = makeLabel "Appearance & Background" 12.0f true Color.White
            lblA.Location <- Point(24, 22)
            cardPanel.Controls.Add lblA

            let chooseBg = new GlassButton("Choose Background Image", accent, None, true, 10)
            chooseBg.Location <- Point(24, 58)
            chooseBg.Size <- Size(210, 38)

            let resetBg =
                new GlassButton("Dynamic (Time of Day)", Color.FromArgb(66, 62, 94), None, false, 10)

            resetBg.Location <- Point(246, 58)
            resetBg.Size <- Size(175, 38)

            let themeBtn =
                new GlassButton(
                    (match settings.Theme with
                     | Light -> "Theme: Light"
                     | Dark -> "Theme: Dark"
                     | Sunset -> "Theme: Dynamic"),
                    Color.FromArgb(66, 62, 94),
                    None,
                    false,
                    10
                )

            themeBtn.Location <- Point(433, 58)
            themeBtn.Size <- Size(145, 38)

            let animation =
                new CheckBox(
                    Text = "Enable smooth animations (60fps)",
                    Checked = settings.AnimationsEnabled,
                    Location = Point(24, 114),
                    ForeColor = Color.White,
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Font = new Font("Segoe UI", 10.5f)
                )

            let lblAcc = makeLabel "Accent Color" 11.0f true muted
            lblAcc.Location <- Point(24, 156)
            cardPanel.Controls.Add lblAcc

            let accPurple =
                new GlassButton("Purple", Color.FromArgb(124, 77, 255), None, true, 9)

            accPurple.Location <- Point(24, 186)
            accPurple.Size <- Size(96, 36)
            let accBlue = new GlassButton("Blue", Color.FromArgb(41, 121, 255), None, true, 9)
            accBlue.Location <- Point(130, 186)
            accBlue.Size <- Size(96, 36)
            let accTeal = new GlassButton("Teal", Color.FromArgb(0, 168, 150), None, true, 9)
            accTeal.Location <- Point(236, 186)
            accTeal.Size <- Size(96, 36)
            let accRose = new GlassButton("Rose", Color.FromArgb(224, 64, 120), None, true, 9)
            accRose.Location <- Point(342, 186)
            accRose.Size <- Size(96, 36)

            let lblData = makeLabel "Data & Backup (UTF-8 CSV)" 11.0f true muted
            lblData.Location <- Point(24, 246)
            cardPanel.Controls.Add lblData

            let exportBtn =
                new GlassButton("Export CSV", Color.FromArgb(36, 98, 165), None, false, 10)

            exportBtn.Location <- Point(24, 278)
            exportBtn.Size <- Size(145, 38)

            let importBtn =
                new GlassButton("Import CSV", Color.FromArgb(66, 62, 94), None, false, 10)

            importBtn.Location <- Point(182, 278)
            importBtn.Size <- Size(145, 38)

            let clearBtn =
                new GlassButton("Clear All Contacts", Color.FromArgb(165, 44, 58), None, false, 10)

            clearBtn.Location <- Point(24, 340)
            clearBtn.Size <- Size(185, 38)

            let btns =
                [
                    chooseBg
                    resetBg
                    themeBtn
                    accPurple
                    accBlue
                    accTeal
                    accRose
                    exportBtn
                    importBtn
                    clearBtn
                ]

            for b in btns do
                cardPanel.Controls.Add b
                b.MouseEnter.Add(fun _ -> wakeAnim ())
                b.MouseLeave.Add(fun _ -> wakeAnim ())

            cardPanel.Controls.Add animation
            animControls <- [ for b in btns -> fun en -> b.StepAnimation(en) ]
            animCheckers <- [ fun () -> btns |> List.exists (fun b -> b.IsAnimating) ]

            chooseBg.Click.Add(fun _ ->
                use ofd = new OpenFileDialog(Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp")

                if ofd.ShowDialog(form) = DialogResult.OK then
                    settings <-
                        { settings with
                            BackgroundPath = Some ofd.FileName
                        }

                    saveSettings settings |> ignore
                    rebuildBg ()
                    form.Invalidate())

            resetBg.Click.Add(fun _ ->
                settings <- { settings with BackgroundPath = None }
                saveSettings settings |> ignore
                rebuildBg ()
                form.Invalidate())

            themeBtn.Click.Add(fun _ ->
                let nextTheme =
                    match settings.Theme with
                    | Light -> Dark
                    | Dark -> Sunset
                    | Sunset -> Light

                settings <- { settings with Theme = nextTheme }
                saveSettings settings |> ignore
                clockCard.Theme <- nextTheme
                renderPage Settings
                form.Invalidate())

            animation.CheckedChanged.Add(fun _ ->
                settings <-
                    { settings with
                        AnimationsEnabled = animation.Checked
                    }

                saveSettings settings |> ignore)

            for btn, hex in
                [
                    accPurple, "#7C4DFF"
                    accBlue, "#2979FF"
                    accTeal, "#00A896"
                    accRose, "#E04078"
                ] do
                btn.Click.Add(fun _ ->
                    settings <- { settings with Accent = hex }
                    saveSettings settings |> ignore
                    renderPage Settings)

            exportBtn.Click.Add(fun _ -> doExportCsv ())
            importBtn.Click.Add(fun _ -> doImportCsv ())

            clearBtn.Click.Add(fun _ ->
                if
                    MessageBox.Show(
                        form,
                        "Delete all contacts?",
                        "Confirm",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning
                    )
                        =
                        DialogResult.Yes
                then
                    let oldPhotos = book |> Map.toList |> List.choose (fun (_, c) -> c.PhotoPath)
                    book <- Map.empty
                    selected <- None
                    persist ()

                    for p in oldPhotos do
                        deleteUnusedImage (Some p) book

                    renderPage Contacts)

        let renderAbout () =
            clearBody ()
            let theme = settings.Theme

            let cardPanel =
                new DoubleBufferedPanel(Location = Point(0, 6), Size = Size(720, 360))

            cardPanel.Paint.Add(fun e ->
                e.Graphics.SmoothingMode <- SmoothingMode.AntiAlias
                drawGlassCard e.Graphics (Rectangle(1, 1, cardPanel.Width - 3, cardPanel.Height - 3)) 16 theme)

            body.Controls.Add cardPanel

            let lines =
                [
                    ("Contact Management System", 17.0f, true, Color.White)
                    ("PL-3 course project - built with F# and Windows Forms", 10.5f, false, muted)
                    ("Version 1.0.0", 10.5f, false, muted)
                    ("Features", 12.0f, true, Color.White)
                    ("•  Add, edit and delete contacts with optional photos", 10.5f, false, Color.White)
                    ("•  Search by name, by phone number, or across all fields", 10.5f, false, Color.White)
                    ("•  Statistics page, CSV import and export", 10.5f, false, Color.White)
                    ("•  Light, Dark and Dynamic (time-of-day) themes", 10.5f, false, Color.White)
                    ("•  Data is saved as JSON in your local app data folder", 10.5f, false, Color.White)
                ]

            let mutable y = 26

            for (text, size, bold, color) in lines do
                let l = makeLabel text size bold color
                l.Location <- Point(28, y)
                cardPanel.Controls.Add l
                y <- y + 36

            animControls <- []
            animCheckers <- []

        let navButtons = ResizeArray<SidebarNavButton * Page>()

        renderPage <-
            fun page ->
                let canAnimate =
                    settings.AnimationsEnabled
                    && form.IsHandleCreated
                    && body.IsHandleCreated
                    && body.Width > 20
                    && body.Height > 20
                    && body.Controls.Count > 0

                let prevBmp =
                    if canAnimate then
                        let bmp = new Bitmap(body.Width, body.Height)
                        body.DrawToBitmap(bmp, Rectangle(0, 0, body.Width, body.Height))
                        overlay.Bounds <- body.Bounds
                        overlay.ShowFrozen(bmp)
                        Some bmp
                    else
                        None

                currentPage <- page

                pageTitle.Text <-
                    match page with
                    | Contacts -> "Welcome Back!"
                    | AddContact -> "Add Contact"
                    | Statistics -> "Statistics"
                    | Settings -> "Settings"
                    | About -> "About"

                subtitle.Text <-
                    match page with
                    | Contacts -> "Manage your contacts easily and efficiently."
                    | AddContact -> "Create a new contact"
                    | Statistics -> "Your contact book at a glance"
                    | Settings -> "Customize your application"
                    | About -> "About this application"

                let accent = parseColorHex settings.Accent defaultPurple

                for nb, p in navButtons do
                    nb.Accent <- accent
                    nb.IsActive <- (p = page)

                sidebar.Invalidate()

                body.SuspendLayout()

                match page with
                | Contacts -> renderContacts ()
                | AddContact -> renderAdd ()
                | Statistics -> renderStatistics ()
                | Settings -> renderSettings ()
                | About -> renderAbout ()

                body.ResumeLayout(true)
                body.PerformLayout()

                match prevBmp with
                | Some prev ->
                    let next = new Bitmap(body.Width, body.Height)
                    body.DrawToBitmap(next, Rectangle(0, 0, body.Width, body.Height))
                    overlay.Bounds <- body.Bounds
                    overlay.Start(prev, next)
                | None -> overlay.Finish()

                wakeAnim ()

        let navTimer = new Timer(Interval = 16)

        navTimer.Tick.Add(fun _ ->
            let en = settings.AnimationsEnabled

            for nb, _ in navButtons do
                nb.StepAnimation(en)

            if not (navButtons |> Seq.exists (fun (nb, _) -> nb.IsAnimating)) then
                navTimer.Stop())

        for label, icon, page in
            [|
                ("Contacts", People, Contacts)
                ("Add Contact", Plus, AddContact)
                ("Statistics", Chart, Statistics)
                ("Settings", Gear, Settings)
                ("About", Info, About)
            |] do
            let b = new SidebarNavButton(label, icon)
            b.Margin <- Padding(0, 4, 0, 4)

            b.Click.Add(fun _ ->
                if page <> currentPage then
                    renderPage page)

            b.MouseEnter.Add(fun _ ->
                if not navTimer.Enabled then
                    navTimer.Start())

            b.MouseLeave.Add(fun _ ->
                if not navTimer.Enabled then
                    navTimer.Start())

            navButtons.Add(b, page)
            nav.Controls.Add b

        form.KeyDown.Add(fun e ->
            if e.Control && e.KeyCode = Keys.N then
                renderPage AddContact
            elif e.Control && e.KeyCode = Keys.F then
                match activeSearchBox with
                | Some sb -> sb.Focus() |> ignore
                | None -> renderPage Contacts
            elif e.KeyCode = Keys.F5 then
                renderPage currentPage
            elif e.KeyCode = Keys.Delete && currentPage = Contacts then
                match activeSearchBox with
                | Some sb when sb.Focused -> ()
                | _ ->
                    match selected with
                    | Some id when
                        MessageBox.Show(
                            form,
                            "Delete selected contact?",
                            "Confirm",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning
                        )
                            =
                            DialogResult.Yes
                        ->
                        let oldPhoto = Map.tryFind id book |> Option.bind (fun c -> c.PhotoPath)

                        match delete book id with
                        | Ok next ->
                            book <- next
                            selected <- None
                            persist ()
                            deleteUnusedImage oldPhoto next
                            renderPage Contacts
                        | Error _ -> ()
                    | _ -> ())

        form.FormClosed.Add(fun _ ->
            weatherCts.Cancel()
            weatherCts.Dispose()
            clockTimer.Stop()
            clockTimer.Dispose()
            animTimer.Stop()
            animTimer.Dispose()
            navTimer.Stop()
            navTimer.Dispose()
            http.Dispose())

        form.Shown.Add(fun _ ->
            fetchWeatherAsync ()

            if not startupErrors.IsEmpty then
                let msg = String.concat "\n\n" startupErrors

                MessageBox.Show(form, msg, "Data Recovery Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                |> ignore

            if not settings.AnimationsEnabled then
                form.Opacity <- 1.0
            else
                let fade = new Timer(Interval = 16)

                fade.Tick.Add(fun _ ->
                    if form.Opacity < 1.0 then
                        form.Opacity <- min 1.0 (form.Opacity + 0.08)
                    else
                        fade.Stop()
                        fade.Dispose())

                fade.Start())

        renderPage Contacts
        Application.Run form
        0

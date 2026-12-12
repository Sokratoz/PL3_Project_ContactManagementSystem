namespace ContactManager

open System
open System.Collections.Generic
open System.Drawing
open System.Drawing.Drawing2D
open System.Drawing.Imaging
open System.Drawing.Text
open System.IO
open System.Windows.Forms

module Controls =
    let internal navy = Color.FromArgb(18, 17, 38)
    let internal card = Color.FromArgb(185, 24, 22, 50)
    let internal cardLight = Color.FromArgb(160, 32, 26, 60)
    let internal muted = Color.FromArgb(186, 182, 214)
    let internal defaultPurple = Color.FromArgb(124, 77, 255)
    let internal avatarPalette =
        [|
            Color.FromArgb(76, 141, 255)
            Color.FromArgb(124, 77, 255)
            Color.FromArgb(37, 184, 123)
            Color.FromArgb(242, 153, 74)
            Color.FromArgb(235, 87, 131)
            Color.FromArgb(43, 181, 208)
        |]

    let internal parseColorHex (hex: string) fallback =
        try
            if String.IsNullOrWhiteSpace hex then
                fallback
            else
                ColorTranslator.FromHtml(hex.Trim())
        with _ ->
            fallback

    let internal lerp (a: float32) (b: float32) (t: float32) = a + (b - a) * t

    let internal blendColor (c1: Color) (c2: Color) (t: float32) =
        let cl = max 0.0f (min 1.0f t)
        let r = int (lerp (float32 c1.R) (float32 c2.R) cl)
        let g = int (lerp (float32 c1.G) (float32 c2.G) cl)
        let b = int (lerp (float32 c1.B) (float32 c2.B) cl)
        let a = int (lerp (float32 c1.A) (float32 c2.A) cl)
        Color.FromArgb(a, r, g, b)

    let internal roundedPath (r: Rectangle) radius =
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

    let internal drawGlassCard (g: Graphics) (rect: Rectangle) radius (theme: Theme) =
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

    type internal IconKind =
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

    let internal drawIcon (g: Graphics) (kind: IconKind) (r: RectangleF) (color: Color) =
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

    type internal DoubleBufferedPanel() as this =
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

    type internal DoubleBufferedTableLayoutPanel() as this =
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

    type internal DoubleBufferedFlowLayoutPanel() as this =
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

    type internal GlassForm() as this =
        inherit Form()

        do
            this.DoubleBuffered <- true

            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint
                ||| ControlStyles.UserPaint
                ||| ControlStyles.OptimizedDoubleBuffer,
                true
            )

    type internal PageTransitionOverlay() as this =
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

    type internal GlassButton(text: string, baseColor: Color, icon: IconKind option, ?isGradient: bool, ?radius: int) as this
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

    type internal SidebarNavButton(text: string, icon: IconKind) as this =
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

    type internal GlassSelectRenderer(accentColor: unit -> Color, themeGetter: unit -> Theme, selectedIdxGetter: unit -> int) =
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

    type internal GlassSelectControl(items: string array) as this =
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

    type internal ThemeSwitch() as this =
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

    let internal photoCache = Dictionary<string, Bitmap>()

    let internal getCachedPhoto (pathOpt: string option) =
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

    let internal drawAvatar (g: Graphics) (contact: Contact) (rect: RectangleF) (fontSize: float32) =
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

    type internal ContactsTableControl() as this =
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

    type internal DetailCardControl() as this =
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

    type internal StatCardControl(title: string, icon: IconKind, iconBg: Color, ?isGreenValue: bool, ?prefixPlus: bool) as this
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

    type internal ClockWeatherCard() as this =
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

    let internal makeLabel text size bold color =
        new Label(
            Text = text,
            AutoSize = true,
            ForeColor = color,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", size, if bold then FontStyle.Bold else FontStyle.Regular)
        )

    type internal PhotoPreviewControl() as this =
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


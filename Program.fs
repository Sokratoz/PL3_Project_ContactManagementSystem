namespace ContactManager

open System
open System.Drawing
open System.Drawing.Drawing2D
open System.Drawing.Text
open System.IO
open System.Net.Http
open System.Text.Json
open System.Threading
open System.Windows.Forms
open ContactManager.ContactService
open ContactManager.Persistence
open ContactManager.Controls

module Program =
    let private http = new HttpClient()
    do http.Timeout <- TimeSpan.FromSeconds(5.0)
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

            let work =
                async {
                    try
                        let url =
                            "https://api.open-meteo.com/v1/forecast?latitude=30.0444&longitude=31.2357&current=temperature_2m,weather_code"

                        let! json = http.GetStringAsync(url, token) |> Async.AwaitTask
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
                        ()
                }

            Async.Start(work, token)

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

        let mutable refreshContactsFn: (bool -> unit) option = None

        let clearBody () =
            animControls <- []
            animCheckers <- []
            activeSearchBox <- None
            activeTable <- None
            refreshContactsFn <- None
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

        let confirmAndDeleteSelected (promptIfEmpty: bool) =
            match selected with
            | None ->
                if promptIfEmpty then
                    MessageBox.Show(
                        form,
                        "Select a contact first.",
                        "Delete Contact",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    )
                    |> ignore
            | Some id ->
                let answer =
                    MessageBox.Show(
                        form,
                        "Delete this contact?",
                        "Confirm",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning
                    )

                if answer = DialogResult.Yes then
                    let oldPhoto = Map.tryFind id book |> Option.bind (fun c -> c.PhotoPath)

                    match delete book id with
                    | Ok next ->
                        book <- next
                        selected <- None
                        persist ()
                        deleteUnusedImage oldPhoto next

                        match refreshContactsFn with
                        | Some fn -> fn true
                        | None -> renderPage Contacts
                    | Error _ -> ()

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

            refreshContactsFn <- Some refreshContacts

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

            addBtn.Click.Add(fun _ -> openAdd ())
            editBtn.Click.Add(fun _ -> openEdit ())
            delBtn.Click.Add(fun _ -> confirmAndDeleteSelected true)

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
                | _ -> confirmAndDeleteSelected false)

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

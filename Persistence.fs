namespace ContactManager

open System
open System.Collections.Generic
open System.Globalization
open System.IO
open System.Text
open System.Text.Json

module Persistence =
    let rootFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContactManagementSystem")

    let imagesFolder = Path.Combine(rootFolder, "images")
    let contactsFile = Path.Combine(rootFolder, "contacts.json")
    let settingsFile = Path.Combine(rootFolder, "settings.json")

    let private legacyRoot =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContactManager")

    let private ensure () =
        Directory.CreateDirectory(rootFolder) |> ignore
        Directory.CreateDirectory(imagesFolder) |> ignore

    let private migrateLegacyIfNeeded () =
        try
            ensure()
            let oldContacts = Path.Combine(legacyRoot, "contacts.json")
            if not (File.Exists contactsFile) && File.Exists oldContacts then
                File.Copy(oldContacts, contactsFile, false)
            let oldSettings = Path.Combine(legacyRoot, "settings.json")
            if not (File.Exists settingsFile) && File.Exists oldSettings then
                File.Copy(oldSettings, settingsFile, false)
            let oldImages = Path.Combine(legacyRoot, "images")
            if Directory.Exists oldImages then
                for f in Directory.GetFiles(oldImages) do
                    let dst = Path.Combine(imagesFolder, Path.GetFileName(f))
                    if not (File.Exists dst) then File.Copy(f, dst, false)
        with _ -> ()

    let private writeJson (writeFn: Utf8JsonWriter -> unit) : string =
        use ms = new MemoryStream()
        let writerOpts = JsonWriterOptions(Indented = true)
        use writer = new Utf8JsonWriter(ms, writerOpts)
        writeFn writer
        writer.Flush()
        Encoding.UTF8.GetString(ms.ToArray())

    let private atomicWriteText (targetPath: string) (content: string) =
        ensure()
        let tmp = targetPath + ".tmp"
        try
            do
                use fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)
                use sw = new StreamWriter(fs, UTF8Encoding(true))
                sw.Write(content)
                sw.Flush()
                fs.Flush(true)
            File.Move(tmp, targetPath, true)
        with _ ->
            try if File.Exists tmp then File.Delete tmp with _ -> ()
            reraise()

    let private backupCorruptFile (filePath: string) =
        try
            if File.Exists filePath then
                let stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)
                let bak = sprintf "%s.corrupt.%s.bak" filePath stamp
                if not (File.Exists bak) then File.Copy(filePath, bak, false)
        with _ -> ()

    let private tryReadOptionalStringProp (el: JsonElement) (propName: string) : string option =
        let mutable prop = Unchecked.defaultof<JsonElement>
        if el.TryGetProperty(propName, &prop) then
            match prop.ValueKind with
            | JsonValueKind.String ->
                let s = prop.GetString()
                if String.IsNullOrWhiteSpace s then None else Some s
            | JsonValueKind.Object ->
                let mutable fields = Unchecked.defaultof<JsonElement>
                if prop.TryGetProperty("Fields", &fields) && fields.ValueKind = JsonValueKind.Array && fields.GetArrayLength() > 0 then
                    let s = fields[0].GetString()
                    if String.IsNullOrWhiteSpace s then None else Some s
                else None
            | _ -> None
        else None

    let private parseContactElement (index: int) (el: JsonElement) : Result<Contact, string> =
        if el.ValueKind <> JsonValueKind.Object then
            Error (sprintf "Record #%d is not a JSON object." index)
        else
            let mutable idEl = Unchecked.defaultof<JsonElement>
            let mutable nameEl = Unchecked.defaultof<JsonElement>
            let mutable phoneEl = Unchecked.defaultof<JsonElement>
            if not (el.TryGetProperty("Id", &idEl)) || idEl.ValueKind <> JsonValueKind.Number then
                Error (sprintf "Record #%d is missing a valid numeric Id." index)
            else
                let okId, id = idEl.TryGetInt32()
                if not okId || id <= 0 then
                    Error (sprintf "Record #%d has an invalid Id." index)
                elif not (el.TryGetProperty("Name", &nameEl)) || nameEl.ValueKind <> JsonValueKind.String || String.IsNullOrWhiteSpace(nameEl.GetString()) then
                    Error (sprintf "Record #%d (Id %d) is missing a valid Name." index id)
                elif not (el.TryGetProperty("Phone", &phoneEl)) || phoneEl.ValueKind <> JsonValueKind.String || String.IsNullOrWhiteSpace(phoneEl.GetString()) then
                    Error (sprintf "Record #%d (Id %d) is missing a valid Phone." index id)
                else
                    let name = nameEl.GetString()
                    let phone = phoneEl.GetString()
                    let mutable emailEl = Unchecked.defaultof<JsonElement>
                    let email =
                        if el.TryGetProperty("Email", &emailEl) then
                            match emailEl.ValueKind with
                            | JsonValueKind.String -> emailEl.GetString()
                            | JsonValueKind.Null -> ""
                            | _ -> ""
                        else ""
                    let mutable createdEl = Unchecked.defaultof<JsonElement>
                    let createdRes =
                        if el.TryGetProperty("CreatedAt", &createdEl) then
                            match createdEl.ValueKind with
                            | JsonValueKind.String ->
                                match DateTime.TryParse(createdEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) with
                                | true, dt -> Ok dt
                                | false, _ -> Error (sprintf "Record #%d (Id %d) has an invalid CreatedAt date." index id)
                            | JsonValueKind.Null -> Ok DateTime.Now
                            | _ -> Error (sprintf "Record #%d (Id %d) has an invalid CreatedAt value." index id)
                        else Ok DateTime.Now
                    match createdRes with
                    | Error msg -> Error msg
                    | Ok createdAt ->
                        let photoPath = tryReadOptionalStringProp el "PhotoPath"
                        Ok { Id = id; Name = name; Phone = phone; Email = email; CreatedAt = createdAt; PhotoPath = photoPath }

    let tryLoadContacts () : Result<Map<int, Contact>, string> =
        try
            migrateLegacyIfNeeded()
            if not (File.Exists contactsFile) then Ok Map.empty
            else
                let raw = File.ReadAllText(contactsFile, Encoding.UTF8)
                if String.IsNullOrWhiteSpace raw then Ok Map.empty
                else
                    use doc = JsonDocument.Parse(raw)
                    if doc.RootElement.ValueKind <> JsonValueKind.Array then
                        backupCorruptFile contactsFile
                        Error "contacts.json root must be a JSON array. Original file was backed up and preserved."
                    else
                        let seenIds = HashSet<int>()
                        let mutable map = Map.empty
                        let mutable idx = 0
                        let mutable failure : string option = None
                        let mutable enumerator = doc.RootElement.EnumerateArray()
                        while failure.IsNone && enumerator.MoveNext() do
                            idx <- idx + 1
                            match parseContactElement idx enumerator.Current with
                            | Error msg -> failure <- Some msg
                            | Ok c ->
                                if seenIds.Contains c.Id then
                                    failure <- Some (sprintf "Duplicate contact Id %d found at record #%d." c.Id idx)
                                else
                                    seenIds.Add(c.Id) |> ignore
                                    map <- Map.add c.Id c map
                        match failure with
                        | Some msg ->
                            backupCorruptFile contactsFile
                            Error ("contacts.json contains invalid data (" + msg + "). Original file was backed up and preserved.")
                        | None -> Ok map
        with ex ->
            backupCorruptFile contactsFile
            Error ("Failed to read contacts.json (original file backed up and preserved): " + ex.Message)

    let loadContacts () : Map<int, Contact> =
        match tryLoadContacts() with
        | Ok m -> m
        | Error _ -> Map.empty

    let saveContacts (book: Map<int, Contact>) : Result<unit, string> =
        try
            let json =
                writeJson (fun w ->
                    w.WriteStartArray()
                    for _, c in book |> Map.toSeq do
                        w.WriteStartObject()
                        w.WriteNumber("Id", c.Id)
                        w.WriteString("Name", c.Name)
                        w.WriteString("Phone", c.Phone)
                        w.WriteString("Email", c.Email)
                        w.WriteString("CreatedAt", c.CreatedAt.ToString("O", CultureInfo.InvariantCulture))
                        match c.PhotoPath with
                        | Some p when not (String.IsNullOrWhiteSpace p) -> w.WriteString("PhotoPath", p)
                        | _ -> w.WriteNull("PhotoPath")
                        w.WriteEndObject()
                    w.WriteEndArray())
            atomicWriteText contactsFile json
            Ok ()
        with ex -> Error ex.Message

    let private themeOfName (s: string) : Theme =
        match (if isNull s then "" else s).Trim().ToLowerInvariant() with
        | "sunset"
        | "dynamic" -> Sunset
        | "light" -> Light
        | _ -> Dark

    let tryLoadSettings () : Result<AppSettings, string> =
        try
            migrateLegacyIfNeeded()
            if not (File.Exists settingsFile) then Ok Defaults.settings
            else
                let raw = File.ReadAllText(settingsFile, Encoding.UTF8)
                if String.IsNullOrWhiteSpace raw then Ok Defaults.settings
                else
                    use doc = JsonDocument.Parse(raw)
                    let root = doc.RootElement
                    if root.ValueKind <> JsonValueKind.Object then
                        backupCorruptFile settingsFile
                        Error "settings.json is invalid. Using defaults without overwriting original file."
                    else
                        let mutable themeEl = Unchecked.defaultof<JsonElement>
                        let theme =
                            if root.TryGetProperty("Theme", &themeEl) then
                                match themeEl.ValueKind with
                                | JsonValueKind.String -> themeOfName (themeEl.GetString())
                                | JsonValueKind.Object ->
                                    let mutable caseEl = Unchecked.defaultof<JsonElement>
                                    if themeEl.TryGetProperty("Case", &caseEl) && caseEl.ValueKind = JsonValueKind.String then themeOfName (caseEl.GetString()) else Dark
                                | _ -> Dark
                            else Dark
                        let mutable accentEl = Unchecked.defaultof<JsonElement>
                        let accent =
                            if root.TryGetProperty("Accent", &accentEl) && accentEl.ValueKind = JsonValueKind.String && not (String.IsNullOrWhiteSpace(accentEl.GetString())) then
                                accentEl.GetString()
                            else Defaults.settings.Accent
                        let bgPath = tryReadOptionalStringProp root "BackgroundPath"
                        let mutable animEl = Unchecked.defaultof<JsonElement>
                        let anim =
                            if root.TryGetProperty("AnimationsEnabled", &animEl) && (animEl.ValueKind = JsonValueKind.True || animEl.ValueKind = JsonValueKind.False) then
                                animEl.GetBoolean()
                            else Defaults.settings.AnimationsEnabled
                        Ok { Theme = theme; Accent = accent; BackgroundPath = bgPath; AnimationsEnabled = anim }
        with ex ->
            backupCorruptFile settingsFile
            Error ("Failed to read settings.json (original file backed up and preserved): " + ex.Message)

    let loadSettings () : AppSettings =
        match tryLoadSettings() with
        | Ok s -> s
        | Error _ -> Defaults.settings

    let saveSettings (settings: AppSettings) : Result<unit, string> =
        try
            let json =
                writeJson (fun w ->
                    w.WriteStartObject()
                    w.WriteString("Theme", (match settings.Theme with Sunset -> "Sunset" | Light -> "Light" | Dark -> "Dark"))
                    w.WriteString("Accent", settings.Accent)
                    match settings.BackgroundPath with
                    | Some p when not (String.IsNullOrWhiteSpace p) -> w.WriteString("BackgroundPath", p)
                    | _ -> w.WriteNull("BackgroundPath")
                    w.WriteBoolean("AnimationsEnabled", settings.AnimationsEnabled)
                    w.WriteEndObject())
            atomicWriteText settingsFile json
            Ok ()
        with ex -> Error ex.Message

    let isValidImageFile (path: string) : bool =
        try
            if String.IsNullOrWhiteSpace path || not (File.Exists path) then false
            else
                use fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                if fs.Length < 12L then false
                else
                    let buf = Array.zeroCreate<byte> 8
                    let read = fs.Read(buf, 0, 8)
                    if read < 4 then false
                    else
                        let isPng = buf[0] = 0x89uy && buf[1] = 0x50uy && buf[2] = 0x4Euy && buf[3] = 0x47uy
                        let isJpg = buf[0] = 0xFFuy && buf[1] = 0xD8uy && buf[2] = 0xFFuy
                        let isBmp = buf[0] = 0x42uy && buf[1] = 0x4Duy
                        let isGif = buf[0] = 0x47uy && buf[1] = 0x49uy && buf[2] = 0x46uy && buf[3] = 0x38uy
                        isPng || isJpg || isBmp || isGif
        with _ -> false

    let copyImageToAppData (sourcePath: string) : Result<string, string> =
        try
            if not (isValidImageFile sourcePath) then
                Error "Selected file is not a valid or readable image."
            else
                ensure()
                let fullSrc = Path.GetFullPath(sourcePath)
                let fullDir = Path.GetFullPath(imagesFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                if fullSrc.StartsWith(fullDir + string Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) then
                    Ok fullSrc
                else
                    let ext =
                        let e = Path.GetExtension(sourcePath)
                        if String.IsNullOrWhiteSpace e then ".png" else e
                    let target = Path.Combine(imagesFolder, Guid.NewGuid().ToString("N") + ext)
                    File.Copy(sourcePath, target, true)
                    Ok target
        with ex -> Error ("Failed to store image: " + ex.Message)

    let deleteUnusedImage (imagePathOpt: string option) (book: Map<int, Contact>) =
        match imagePathOpt with
        | Some p when not (String.IsNullOrWhiteSpace p) ->
            try
                let fullTarget = Path.GetFullPath(p)
                let fullDir = Path.GetFullPath(imagesFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                let inAppImages = fullTarget.StartsWith(fullDir + string Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                let stillUsed =
                    book
                    |> Map.exists (fun _ c ->
                        match c.PhotoPath with
                        | Some cp -> String.Equals(Path.GetFullPath(cp), fullTarget, StringComparison.OrdinalIgnoreCase)
                        | None -> false)
                if inAppImages && not stillUsed && File.Exists fullTarget then
                    File.Delete fullTarget
            with _ -> ()
        | _ -> ()

    let private csvEscape (s: string) =
        let safe = if isNull s then "" else s
        "\"" + safe.Replace("\"", "\"\"") + "\""

    let tryExportCsv (path: string) (contacts: Contact list) : Result<unit, string> =
        try
            let sb = StringBuilder()
            sb.AppendLine("Id,Name,Phone,Email,CreatedAt,PhotoPath") |> ignore
            for c in contacts do
                let row =
                    String.Join(",",
                        [| string c.Id
                           csvEscape c.Name
                           csvEscape c.Phone
                           csvEscape c.Email
                           csvEscape (c.CreatedAt.ToString("O", CultureInfo.InvariantCulture))
                           csvEscape (defaultArg c.PhotoPath "") |])
                sb.AppendLine(row) |> ignore
            let tmp = path + ".tmp"
            try
                do
                    use fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)
                    use sw = new StreamWriter(fs, UTF8Encoding(true))
                    sw.Write(sb.ToString())
                    sw.Flush()
                    fs.Flush(true)
                File.Move(tmp, path, true)
                Ok ()
            with _ ->
                try if File.Exists tmp then File.Delete tmp with _ -> ()
                reraise()
        with ex -> Error ex.Message

    let exportCsv (path: string) (contacts: Contact list) : unit =
        match tryExportCsv path contacts with
        | Ok () -> ()
        | Error msg -> failwith msg

    let private parseCsvRecords (content: string) : Result<string array list, string> =
        let records = ResizeArray<string array>()
        let fields = ResizeArray<string>()
        let sb = StringBuilder()
        let mutable inQuotes = false
        let mutable i = 0
        let text = if content.Length > 0 && content[0] = '\uFEFF' then content.Substring(1) else content
        while i < text.Length do
            let ch = text[i]
            if inQuotes then
                if ch = '"' then
                    if i + 1 < text.Length && text[i + 1] = '"' then
                        sb.Append('"') |> ignore
                        i <- i + 1
                    else
                        inQuotes <- false
                else
                    sb.Append(ch) |> ignore
            else
                if ch = '"' then
                    inQuotes <- true
                elif ch = ',' then
                    fields.Add(sb.ToString())
                    sb.Clear() |> ignore
                elif ch = '\r' || ch = '\n' then
                    if ch = '\r' && i + 1 < text.Length && text[i + 1] = '\n' then i <- i + 1
                    fields.Add(sb.ToString())
                    sb.Clear() |> ignore
                    if fields.Count > 1 || (fields.Count = 1 && not (String.IsNullOrWhiteSpace fields[0])) then
                        records.Add(fields.ToArray())
                    fields.Clear()
                else
                    sb.Append(ch) |> ignore
            i <- i + 1
        if inQuotes then
            Error "Malformed CSV: unclosed quoted field at end of file."
        else
            if sb.Length > 0 || fields.Count > 0 then
                fields.Add(sb.ToString())
                if fields.Count > 1 || (fields.Count = 1 && not (String.IsNullOrWhiteSpace fields[0])) then
                    records.Add(fields.ToArray())
            Ok (records |> Seq.toList)

    let tryImportCsv (path: string) : Result<Contact array * string list, string> =
        try
            if not (File.Exists path) then Error "CSV file does not exist."
            else
                let content = File.ReadAllText(path, Encoding.UTF8)
                if String.IsNullOrWhiteSpace content then Error "CSV file is empty."
                else
                    match parseCsvRecords content with
                    | Error msg -> Error msg
                    | Ok [] -> Error "CSV file has no records."
                    | Ok (header :: rows) ->
                        let findCol (names: string list) =
                            header |> Array.tryFindIndex (fun h ->
                                let clean = h.Trim().ToLowerInvariant()
                                names |> List.exists (fun n -> clean = n))
                        match findCol [ "name" ], findCol [ "phone"; "phone number"; "phonenumber" ] with
                        | None, _ | _, None ->
                            Error "Invalid CSV header. Required columns: Name, Phone."
                        | Some nameIdx, Some phoneIdx ->
                            let idIdx = findCol [ "id" ]
                            let emailIdx = findCol [ "email" ]
                            let createdIdx = findCol [ "createdat"; "created_at"; "created" ]
                            let photoIdx = findCol [ "photopath"; "photo" ]
                            let valid = ResizeArray<Contact>()
                            let warnings = ResizeArray<string>()
                            for idx, cols in rows |> List.indexed do
                                let rowNum = idx + 2
                                let getCol (iOpt: int option) =
                                    match iOpt with
                                    | Some i when i >= 0 && i < cols.Length -> cols[i].Trim()
                                    | _ -> ""
                                let name = getCol (Some nameIdx)
                                let phone = getCol (Some phoneIdx)
                                let email = getCol emailIdx
                                if String.IsNullOrWhiteSpace name || String.IsNullOrWhiteSpace phone then
                                    warnings.Add(sprintf "Row %d skipped: missing Name or Phone." rowNum)
                                else
                                    let id =
                                        match Int32.TryParse(getCol idIdx, NumberStyles.Integer, CultureInfo.InvariantCulture) with
                                        | true, v when v > 0 -> v
                                        | _ -> 0
                                    let createdRaw = getCol createdIdx
                                    let createdAt =
                                        if String.IsNullOrWhiteSpace createdRaw then DateTime.Now
                                        else
                                            match DateTime.TryParse(createdRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) with
                                            | true, dt -> dt
                                            | _ -> DateTime.Now
                                    let photoRaw = getCol photoIdx
                                    let photo =
                                        if String.IsNullOrWhiteSpace photoRaw then None
                                        else
                                            match copyImageToAppData photoRaw with
                                            | Ok stored -> Some stored
                                            | Error _ -> None
                                    valid.Add({ Id = id; Name = name; Phone = phone; Email = email; CreatedAt = createdAt; PhotoPath = photo })
                            Ok (valid.ToArray(), warnings |> Seq.toList)
        with ex -> Error ("Failed to import CSV: " + ex.Message)

    let importCsv (path: string) : Contact array =
        match tryImportCsv path with
        | Ok (contacts, _) -> contacts
        | Error _ -> [||]

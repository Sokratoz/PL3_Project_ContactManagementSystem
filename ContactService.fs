namespace ContactManager

open System
open System.Net.Mail
open System.Text.RegularExpressions

module ContactService =
    type ValidationError =
        | EmptyName
        | InvalidName
        | InvalidPhone
        | InvalidEmail
        | DuplicatePhone
        | NotFound

    let normalizeName (name: string) =
        if isNull name then ""
        else Regex.Replace(name.Trim(), @"\s+", " ")

    let normalizePhone (phone: string) =
        if isNull phone then ""
        else phone.Trim().Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "")

    let canonicalPhone (phone: string) =
        let p = normalizePhone phone
        if p.StartsWith("+20", StringComparison.Ordinal) && p.Length = 13 then
            "0" + p.Substring(3)
        else p

    let validName (name: string) =
        let n = normalizeName name
        n.Length >= 2 &&
        n.Length <= 80 &&
        Regex.IsMatch(n, @"^[\p{L}\p{M}][\p{L}\p{M}\s\.\-']*$")

    // Accepts Egyptian mobiles (01x / +201x), Egyptian landlines (0 + area code),
    // and general international numbers (optional +, 7-15 digits).
    let validPhone (phone: string) =
        let p = normalizePhone phone
        Regex.IsMatch(p, @"^(01[0125][0-9]{8}|\+20(10|11|12|15)[0-9]{8})$")
        || Regex.IsMatch(p, @"^0[2-9][0-9]{7,8}$")
        || Regex.IsMatch(p, @"^\+[1-9][0-9]{6,14}$")

    let validEmail (email: string) =
        if String.IsNullOrWhiteSpace email then true
        else
            let trimmed = email.Trim()
            if trimmed.Length > 254 || trimmed.Contains("..") then false
            else
                try
                    let addr = MailAddress(trimmed)
                    addr.Address = trimmed &&
                    Regex.IsMatch(trimmed, @"^[^@\s]+@[^@\s.]+\.[^@\s.]{2,}$")
                with _ -> false

    let validate (book: Map<int, Contact>) (id: int option) name phone email =
        let cleanName = normalizeName name
        if String.IsNullOrWhiteSpace cleanName then Error EmptyName
        elif not (validName cleanName) then Error InvalidName
        elif not (validPhone phone) then Error InvalidPhone
        elif not (validEmail email) then Error InvalidEmail
        elif book |> Map.exists (fun key c -> Some key <> id && canonicalPhone c.Phone = canonicalPhone phone) then Error DuplicatePhone
        else Ok ()

    let addWithTimestamp (createdAt: DateTime) book name phone email photo =
        match validate book None name phone email with
        | Error e -> Error e
        | Ok () ->
            let id = if Map.isEmpty book then 1 else (book |> Map.toSeq |> Seq.map fst |> Seq.max) + 1
            let cleanEmail = if isNull email then "" else email.Trim()
            let c =
                { Id = id
                  Name = normalizeName name
                  Phone = normalizePhone phone
                  Email = cleanEmail
                  CreatedAt = createdAt
                  PhotoPath = photo }
            Ok (Map.add id c book, c)

    let add book name phone email photo =
        addWithTimestamp DateTime.Now book name phone email photo

    let update book id name phone email photo =
        match Map.tryFind id book with
        | None -> Error NotFound
        | Some old ->
            match validate book (Some id) name phone email with
            | Error e -> Error e
            | Ok () ->
                let cleanEmail = if isNull email then "" else email.Trim()
                let c =
                    { old with
                        Name = normalizeName name
                        Phone = normalizePhone phone
                        Email = cleanEmail
                        PhotoPath = photo }
                Ok (Map.add id c book, c)

    let delete book id =
        if Map.containsKey id book then Ok (Map.remove id book)
        else Error NotFound

    let all (book: Map<int, Contact>) =
        book |> Map.toList |> List.map snd |> List.sortByDescending (fun c -> c.Id)

    type SearchMode =
        | AllFields
        | ByName
        | ByPhone

    let private nameMatches (q: string) (c: Contact) =
        c.Name.ToLowerInvariant().Contains q

    let private phoneMatches (q: string) (c: Contact) =
        let qPhone = canonicalPhone q
        c.Phone.Contains q ||
        (qPhone <> "" && (canonicalPhone c.Phone).Contains qPhone)

    let private emailMatches (q: string) (c: Contact) =
        c.Email.ToLowerInvariant().Contains q

    let searchBy (mode: SearchMode) (book: Map<int, Contact>) (query: string) =
        let q = if isNull query then "" else (normalizeName query).ToLowerInvariant()
        let predicate =
            match mode with
            | AllFields -> fun c -> nameMatches q c || phoneMatches q c || emailMatches q c
            | ByName -> nameMatches q
            | ByPhone -> phoneMatches q
        all book |> List.filter (fun c -> q = "" || predicate c)

    let search (book: Map<int, Contact>) (query: string) =
        searchBy AllFields book query

    let private toLocalDate (dt: DateTime) =
        let local =
            match dt.Kind with
            | DateTimeKind.Utc -> dt.ToLocalTime()
            | _ -> dt
        local.Date

    let stats (book: Map<int, Contact>) =
        let cs = all book
        let today = DateTime.Now.Date
        let weekStart = today.AddDays(-6.0)
        let withEmail = cs |> List.filter (fun c -> not (String.IsNullOrWhiteSpace c.Email) && validEmail c.Email) |> List.length
        let withPhone = cs |> List.filter (fun c -> validPhone c.Phone) |> List.length
        let thisWeek =
            cs
            |> List.filter (fun c ->
                let d = toLocalDate c.CreatedAt
                d >= weekStart && d <= today)
            |> List.length
        (cs.Length, withEmail, withPhone, thisWeek)

    let groupByDate (book: Map<int, Contact>) =
        all book
        |> List.groupBy (fun c -> toLocalDate c.CreatedAt)
        |> List.sortBy fst

    let topEmailDomains (book: Map<int, Contact>) (limit: int) =
        all book
        |> List.choose (fun c ->
            if not (String.IsNullOrWhiteSpace c.Email) && validEmail c.Email && c.Email.Contains("@") then
                let parts = c.Email.Split('@')
                if parts.Length = 2 && not (String.IsNullOrWhiteSpace parts[1]) then
                    Some(parts[1].Trim().ToLowerInvariant())
                else None
            else None)
        |> List.groupBy id
        |> List.map (fun (domain, items) -> domain, items.Length)
        |> List.sortBy (fun (domain, cnt) -> -cnt, domain)
        |> List.truncate (max 1 limit)

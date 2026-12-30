using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GestorReservas.Application.Common;

namespace GestorReservas.Application.Websites;

/// <summary>Una reserva recibida, con los datos que se reconocieron. Lo que falta queda en null.</summary>
public sealed record WebOrder(
    string? Product, DateOnly? Date, TimeOnly? Time, int? People,
    string? FirstName, string? LastName, string? Email, string? Phone, string? Notes, string? Pickup);

/// <summary>Los datos de una reserva tal como llegaron: nombre del campo → valor.</summary>
public sealed record RawOrder(Dictionary<string, string> Fields, string Reference, string? SiteStatus, bool IsWooCommerce);

/// <summary>
/// Lee lo que mandan las webs (bloque 12). Cada web usa sus propios nombres: se aplana el JSON o el formulario a una lista
/// de campos y cada dato se busca primero en el FieldMap de la conexión y luego entre los nombres comunes. Los pedidos de
/// WooCommerce traen un producto por línea y se separan: una reserva por línea.
/// </summary>
public static class WebOrderReader
{
    private const int MaxFields = 300, MaxValue = 1000, MaxDepth = 12, MaxOrders = 50;

    /// <summary>Datos que se pueden indicar en el FieldMap.</summary>
    public static readonly string[] FieldNames =
        ["product", "date", "time", "people", "name", "firstName", "lastName", "email", "phone", "notes", "pickup", "reference"];

    // En orden de prioridad, sin tildes ni signos. Se comparan con el nombre del campo, solo o con el de su grupo (customer.name = customername).
    private static readonly Dictionary<string, string[]> Known = new()
    {
        ["product"] = ["lineitemsname", "tourname", "nombretour", "nombredeltour", "productname", "producto", "product", "tour", "servicename", "service", "servicio", "activityname", "activity", "actividad", "experience"],
        ["date"] = ["tourdate", "fechatour", "fechadeltour", "bookingdate", "traveldate", "visitdate", "startdate", "fechainicio", "date", "yourdate", "fecha"],
        ["time"] = ["tourtime", "horatour", "horadeltour", "bookingtime", "starttime", "horainicio", "time", "hora", "horario"],
        ["people"] = ["numberofpeople", "numeropersonas", "numerodepersonas", "cantidadpersonas", "cantidaddepersonas", "people", "personas", "pax", "participants", "participantes", "guests", "travelers", "travellers", "persons", "quantity", "qty", "cantidad"],
        ["firstName"] = ["billingfirstname", "customerfirstname", "firstname", "primernombre"],
        ["lastName"] = ["billinglastname", "customerlastname", "lastname", "apellidos", "apellido"],
        ["name"] = ["customername", "clientname", "nombrecliente", "nombredelcliente", "fullname", "nombrecompleto", "yourname", "nombre", "cliente"],
        ["email"] = ["billingemail", "customeremail", "email", "youremail", "correo", "correoelectronico", "mail"],
        ["phone"] = ["billingphone", "customerphone", "phone", "phonenumber", "yourphone", "telefono", "tel", "whatsapp", "celular", "movil"],
        ["notes"] = ["customernote", "notes", "notas", "comments", "comentarios", "message", "yourmessage", "mensaje"],
        ["pickup"] = ["pickupaddress", "pickuplocation", "pickuppoint", "pickup", "lugarpickup", "lugarderecogida", "hotelname", "hotel"],
        // "id" no está a propósito: en muchos formularios es el número del formulario, igual en todas las reservas.
        ["reference"] = ["bookingreference", "bookingid", "bookingnumber", "reservationid", "orderid", "ordernumber", "confirmationcode", "reference", "referencia"],
        ["status"] = ["bookingstatus", "orderstatus", "status"],
    };

    private static readonly string[] CancelledStatuses = ["cancelled", "canceled", "cancelada", "cancelado", "refunded", "trash"];
    private static readonly string[] WooUnpaid = ["pending", "failed", "onhold", "checkoutdraft", "autodraft", "draft"];

    public static bool IsCancelled(string? status) => CancelledStatuses.Contains(Normalize(status));

    /// <summary>En WooCommerce el pedido llega antes de pagarse: solo cuenta cuando está en proceso o completado.</summary>
    public static bool IsNotReady(RawOrder o) => o.IsWooCommerce && WooUnpaid.Contains(Normalize(o.SiteStatus));

    // ---------- Leer ----------

    /// <summary>Null si no es JSON ni un formulario.</summary>
    public static IReadOnlyList<RawOrder>? Parse(string body, string? contentType, IReadOnlyDictionary<string, string> map)
    {
        body = body.Trim().TrimStart('\uFEFF');
        if (contentType?.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) == true && !body.StartsWith('{') && !body.StartsWith('['))
            return [Generic(ParseForm(body), map)];
        try
        {
            using var doc = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 64 });
            var roots = doc.RootElement.ValueKind switch
            {
                JsonValueKind.Object => [doc.RootElement],
                JsonValueKind.Array => doc.RootElement.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).ToList(),
                _ => new List<JsonElement>(),
            };
            if (roots.Count > MaxOrders)
                throw new ValidationException(new Dictionary<string, string[]> { ["body"] = [$"At most {MaxOrders} bookings per request."] });
            return roots.Count == 0 ? null : roots.SelectMany(r => FromJson(r, map)).ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IEnumerable<RawOrder> FromJson(JsonElement root, IReadOnlyDictionary<string, string> map)
    {
        if (!root.TryGetProperty("line_items", out var lines) || lines.ValueKind != JsonValueKind.Array || !root.TryGetProperty("id", out var orderId))
        {
            var fields = NewFields();
            Flatten(root, "", fields, 0);
            yield return Generic(fields, map);
            yield break;
        }
        var common = NewFields();
        foreach (var p in root.EnumerateObject().Where(p => p.Name != "line_items"))
            Flatten(p.Value, p.Name, common, 1);
        foreach (var line in lines.EnumerateArray().Where(l => l.ValueKind == JsonValueKind.Object).Take(MaxOrders))
        {
            // Primero la línea, para que un pedido largo no la deje por fuera del máximo de campos.
            var fields = NewFields();
            Flatten(line, "line_items", fields, 1);
            foreach (var (k, v) in common)
                if (fields.Count < MaxFields) fields.TryAdd(k, v);
            var lineId = line.TryGetProperty("id", out var l) ? l.ToString() : "0";
            yield return new RawOrder(fields, Cut($"{orderId}-{lineId}", 200)!, common.GetValueOrDefault("status"), true);
        }
    }

    private static RawOrder Generic(Dictionary<string, string> fields, IReadOnlyDictionary<string, string> map) =>
        new(fields, Cut(Find(fields, map, "reference"), 200) ?? "sha256:" + Hash(ToJson(fields)), Find(fields, map, "status"), false);

    private static Dictionary<string, string> NewFields() => new(StringComparer.OrdinalIgnoreCase);

    private static void Flatten(JsonElement e, string path, Dictionary<string, string> into, int depth)
    {
        if (depth > MaxDepth || into.Count >= MaxFields) return;
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                    Flatten(p.Value, path.Length == 0 ? p.Name : $"{path}.{p.Name}", into, depth + 1);
                break;
            case JsonValueKind.Array:
                var i = 0;
                foreach (var item in e.EnumerateArray())
                {
                    // Listas de { key, value } (los datos extra de WooCommerce): el nombre del campo es la clave.
                    if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String
                        && item.TryGetProperty("value", out var value))
                        Flatten(value, $"{path}.{key.GetString()}", into, depth + 1);
                    else
                        Flatten(item, $"{path}.{i}", into, depth + 1);
                    i++;
                }
                break;
            case JsonValueKind.Null or JsonValueKind.Undefined:
                break;
            default:
                Add(into, path, e.ToString());
                break;
        }
    }

    private static Dictionary<string, string> ParseForm(string body)
    {
        var fields = NewFields();
        foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            Add(fields, Decode(parts[0]), parts.Length > 1 ? Decode(parts[1]) : "");
        }
        return fields;
        static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
    }

    private static void Add(Dictionary<string, string> into, string path, string value)
    {
        value = value.Trim();
        if (value.Length > 0 && path.Length is > 0 and <= 200 && into.Count < MaxFields)
            into.TryAdd(path, Cut(value, MaxValue)!);
    }

    // ---------- Reconocer ----------

    public static string? StatusOf(IReadOnlyDictionary<string, string> f, IReadOnlyDictionary<string, string> map) => Find(f, map, "status");

    public static WebOrder Extract(IReadOnlyDictionary<string, string> f, IReadOnlyDictionary<string, string> map, string dateOrder)
    {
        var dateText = Find(f, map, "date");
        var date = ParseDate(dateText, dateOrder, out var timeInDate);
        var first = Find(f, map, "firstName");
        var last = Find(f, map, "lastName");
        var full = Find(f, map, "name");
        if (first is null && full is not null)
        {
            // Con apellido aparte, "nombre" es solo el nombre.
            var parts = last is null ? full.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [full];
            first = parts.ElementAtOrDefault(0);
            last ??= parts.ElementAtOrDefault(1);
        }
        var email = Find(f, map, "email");
        return new WebOrder(
            Cut(Find(f, map, "product"), 200), date, ParseTime(Find(f, map, "time")) ?? timeInDate, ParsePeople(Find(f, map, "people")),
            Cut(first, 100), Cut(last, 100),
            email is { Length: <= 255 } && email.Contains('@') ? email : null,
            Cut(Find(f, map, "phone"), 50), Cut(Find(f, map, "notes"), 1000), Cut(Find(f, map, "pickup"), 500));
    }

    private static string? Find(IReadOnlyDictionary<string, string> f, IReadOnlyDictionary<string, string> map, string name)
    {
        // Si la empresa indicó el campo, no se adivina otro.
        if (map.TryGetValue(name, out var path) && path.Length > 0)
            return f.FirstOrDefault(x => string.Equals(x.Key, path, StringComparison.OrdinalIgnoreCase)).Value;
        var candidates = f.Select(x =>
        {
            var parts = x.Key.Split('.');
            return (Last: Normalize(parts[^1]), Pair: parts.Length > 1 ? Normalize(parts[^2] + parts[^1]) : "", x.Value);
        }).ToList();
        foreach (var known in Known[name])
            foreach (var c in candidates)
                if (c.Pair == known || c.Last == known)
                    return c.Value;
        // "name" suelto puede ser del tour, de la web o del cliente: solo se toma si es un campo de primer nivel.
        return name == "name" ? f.FirstOrDefault(x => string.Equals(x.Key, "name", StringComparison.OrdinalIgnoreCase)).Value : null;
    }

    private static int? ParsePeople(string? s)
    {
        if (s is null) return null;
        // "2", "2 personas" o "2.0"; nunca "2 adultos, 1 niño", que hay que revisar.
        var numbers = System.Text.RegularExpressions.Regex.Matches(s, @"\d+(?:\.0+)?");
        return numbers.Count == 1 && int.TryParse(numbers[0].Value.Split('.')[0], out var n) && n > 0 ? n : null;
    }

    private static readonly CultureInfo[] Cultures = [CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("es")];

    public static DateOnly? ParseDate(string? s, string dateOrder, out TimeOnly? time)
    {
        time = null;
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        // 2027-01-15, 2027-01-15T09:00:00-06:00 o 2027-01-15 09:00: vale la fecha y hora escritas, sin convertir la zona.
        if (s.Length >= 10 && DateOnly.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)
            && (s.Length == 10 || s[10] is 'T' or ' '))
        {
            // Una fecha con hora en UTC puede ser otro día aquí: mejor que la revise una persona, salvo medianoche exacta.
            var rest = s.Length > 11 ? s[11..] : "";
            var clock = rest.Length >= 5 ? ParseTime(rest[..5]) : null;
            if (rest.EndsWith('Z') && clock is { } z && z != TimeOnly.MinValue) return null;
            time = clock == TimeOnly.MinValue ? null : clock;
            return iso;
        }
        string[] numeric = dateOrder == "MDY" ? ["M/d/yyyy", "M-d-yyyy", "M.d.yyyy"] : ["d/M/yyyy", "d-M-yyyy", "d.M.yyyy"];
        string[] formats = [.. numeric, "yyyy/M/d", "yyyyMMdd", "d MMMM yyyy", "d MMM yyyy", "MMMM d, yyyy", "MMM d, yyyy", "MMMM d yyyy",
            "d 'de' MMMM 'de' yyyy", "d 'de' MMMM, yyyy", "dddd, d 'de' MMMM 'de' yyyy", "dddd, MMMM d, yyyy"];
        foreach (var culture in Cultures)
            if (DateOnly.TryParseExact(s, formats, culture, DateTimeStyles.AllowWhiteSpaces, out var d))
                return d;
        return null;
    }

    public static TimeOnly? ParseTime(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        // "8:30 a. m." → "8:30 am"
        var clean = s.Trim().ToLowerInvariant().Replace(".", "").Replace(" m", "m").Replace("hrs", "").Trim();
        return TimeOnly.TryParseExact(clean, ["H:mm", "HH:mm", "H:mm:ss", "h:mm tt", "h:mmtt", "h tt", "htt"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
    }

    // ---------- Ayudantes ----------

    public static string ToJson(Dictionary<string, string> fields) => JsonSerializer.Serialize(fields);

    public static Dictionary<string, string> FromStored(string? json) => string.IsNullOrWhiteSpace(json)
        ? NewFields()
        : new(JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [], StringComparer.OrdinalIgnoreCase);

    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string? Cut(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var v && v.Length <= max ? v : value.Trim()[..max];

    private static string Normalize(string? s)
    {
        if (s is null) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }
}

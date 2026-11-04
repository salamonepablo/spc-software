namespace SPC.Shared.Formatting;

/// <summary>
/// Spells amounts in Spanish for printed documents: "&lt;words&gt; pesos con NN/100".
/// </summary>
public static class SpanishAmountInWords
{
    private static readonly string[] Units =
    [
        "cero", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve",
        "diez", "once", "doce", "trece", "catorce", "quince", "dieciséis", "diecisiete", "dieciocho", "diecinueve",
        "veinte", "veintiuno", "veintidós", "veintitrés", "veinticuatro", "veinticinco", "veintiséis", "veintisiete", "veintiocho", "veintinueve"
    ];

    private static readonly string[] Tens = ["", "", "", "treinta", "cuarenta", "cincuenta", "sesenta", "setenta", "ochenta", "noventa"];

    private static readonly string[] Hundreds =
    [
        "", "ciento", "doscientos", "trescientos", "cuatrocientos", "quinientos", "seiscientos", "setecientos", "ochocientos", "novecientos"
    ];

    public static string Format(decimal amount)
    {
        var rounded = Math.Round(Math.Abs(amount), 2, MidpointRounding.AwayFromZero);
        var pesos = (long)Math.Truncate(rounded);
        var cents = (int)((rounded - pesos) * 100);
        var sign = amount < 0 && rounded > 0 ? "menos " : "";
        return $"{sign}{NumberToWords(pesos)} pesos con {cents:D2}/100";
    }

    public static string NumberToWords(long number)
    {
        if (number < 0)
            return "menos " + NumberToWords(-number);
        if (number == 0)
            return Units[0];

        var parts = new List<string>();
        var millions = number / 1_000_000;
        var thousands = number / 1000 % 1000;
        var rest = number % 1000;

        if (millions == 1)
            parts.Add("un millón");
        else if (millions > 1)
            parts.Add(Apocopate(NumberToWords(millions)) + " millones");

        if (thousands == 1)
            parts.Add("mil");
        else if (thousands > 1)
            parts.Add(Apocopate(BelowThousand(thousands)) + " mil");

        if (rest > 0)
            parts.Add(BelowThousand(rest));

        return string.Join(' ', parts);
    }

    private static string BelowThousand(long number)
    {
        if (number == 100)
            return "cien";

        var hundreds = number / 100;
        var rest = number % 100;
        var words = new List<string>();
        if (hundreds > 0)
            words.Add(Hundreds[hundreds]);
        if (rest > 0)
            words.Add(BelowHundred(rest));
        return string.Join(' ', words);
    }

    private static string BelowHundred(long number) =>
        number < 30
            ? Units[number]
            : Tens[number / 10] + (number % 10 == 0 ? "" : " y " + Units[number % 10]);

    // "uno" shortens to "un" (and "veintiuno" to "veintiún") before "mil" and "millones".
    private static string Apocopate(string words) =>
        words.EndsWith("veintiuno", StringComparison.Ordinal) ? words[..^9] + "veintiún"
        : words.EndsWith("uno", StringComparison.Ordinal) ? words[..^1]
        : words;
}

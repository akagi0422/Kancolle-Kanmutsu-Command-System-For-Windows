# Optional regeneration only. The app and normal builds use the checked-in table.
# Generate single-character readings through the ICU transforms provided by Windows.
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class HanReadings
{
    [DllImport("icu.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    static extern IntPtr utrans_openU(string id, int length, int direction, string rules,
        int rulesLength, IntPtr parseError, ref int error);

    [DllImport("icu.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    static extern void utrans_transUChars(IntPtr handle, [In, Out] StringBuilder text, ref int length,
        int capacity, int start, ref int limit, ref int error);

    [DllImport("icu.dll", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    static extern void utrans_close(IntPtr handle);

    public static string[] Lookup(string id, string input)
    {
        int status = 0;
        IntPtr handle = utrans_openU(id, id.Length, 0, null, 0, IntPtr.Zero, ref status);
        if (handle == IntPtr.Zero || status > 0) throw new Exception("Cannot start ICU: " + status);
        try
        {
            var text = new StringBuilder(input, input.Length * 8);
            int length = input.Length, limit = length;
            utrans_transUChars(handle, text, ref length, text.Capacity, 0, ref limit, ref status);
            if (status > 0) throw new Exception("Transliteration failed: " + status);
            return text.ToString().Split('|');
        }
        finally { utrans_close(handle); }
    }
}
'@

# Isolate characters so neighbouring code points do not form phrases.
$chars = [char[]](@(0x3007) + (0x3400..0x4DBF) + (0x4E00..0x9FFF) + (0xF900..0xFAFF))
$groups = [System.Collections.Generic.SortedDictionary[string,object]]::new([StringComparer]::Ordinal)
for ($start = 0; $start -lt $chars.Length; $start += 512) {
    $chunk = $chars[$start..([Math]::Min($start + 511, $chars.Length - 1))]
    $simple = [HanReadings]::Lookup("Traditional-Simplified", ($chunk -join '|'))
    $readings = [HanReadings]::Lookup("Han-Latin; Latin-ASCII; Lower", ($simple -join '|'))
    if ($readings.Length -ne $chunk.Length) { throw 'Mismatched reading count' }
    for ($i = 0; $i -lt $chunk.Length; $i++) {
        $syllable = $readings[$i]
        if ($syllable -cnotmatch '^[a-z]+$' -or $simple[$i].Length -ne 1) { continue }
        if (!$groups.ContainsKey($syllable)) {
            $groups[$syllable] = [System.Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
        }
        $forms = $groups[$syllable]
        $key = $simple[$i]
        if (!$forms.ContainsKey($key)) { $forms[$key] = $key }
        if ($key[0] -ne $chunk[$i]) { $forms[$key] += $chunk[$i] }
    }
}
if ($groups.Count -lt 390) { throw 'Incomplete Han-Latin data' }
# Each whitespace-separated group starts with the simplified form, followed by its variants.
$lines = foreach ($pair in $groups.GetEnumerator()) { $pair.Key + ' ' + ($pair.Value.Values -join ' ') }
[IO.File]::WriteAllText((Join-Path $PSScriptRoot '..\Pinyin.txt'), ($lines -join "`n") + "`n", [Text.UTF8Encoding]::new($false))

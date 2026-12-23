using System.Globalization;
using System.Text;

namespace Nagi.Core;

public enum ChallengeEntry { Isolated, Waiting, NoSignal, WrongSource, WrongLayout, WrongCar, Practice, Active }

public static class ChallengeRules
{
    public const int Target = 1000;
    private static string Id(string? name)
    {
        var s = new StringBuilder();
        foreach (var c in (name ?? "").Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
                s.Append(char.ToLowerInvariant(c));
        var id = s.ToString();
        return id.StartsWith("ks", StringComparison.Ordinal) ? id[2..] : id;
    }

    // Explicit entries only. A road car or one-make cup with "GT3" in its name is not a GT3 entry.
    public static bool IsGt3(string? car) => Id(car) is
        "bmwm4gt3" or "bmwm4gt3evo" or "ferrari296gt3" or "ferrari296gt3evo" or "fordmustanggt3" or
        "audir8lmsgt3evo2" or "audir8lmsgt3evoii" or "audir8lmsgt3evo" or
        "porsche911gt3r992" or "porsche992gt3r" or "porsche911gt3r" or
        "mercedesamggt3" or "mercedesamggt3evo" or "mercedesamggt3evo2020" or
        "lamborghinihuracangt3evo" or "lamborghinihuracangt3evo2" or
        "mclaren720sgt3" or "mclaren720sgt3evo" or
        "astonmartinvantageamrgt3" or "astonmartinvantageamrgt3evo" or
        "chevroletcorvettez06gt3r" or "corvettez06gt3r" or "lexusrcfgt3" or "hondansxgt3evo";

    public static bool IsGrandPrix(SessionInfo info)
    {
        var track = Id(info.Track);
        var layout = Id(info.Layout);
        if (info.TrackLengthM is not (>= 5000 and <= 5300) || info.OpenRoute) return false;
        return (track is "nurburgringgp" or "nurburgringgrandprix" &&
                layout is "" or "gp" or "grandprix" or "full" or "nurburgringgp" or "gpstrecke" or "gpf1" or "gpcircuit")
            || (track is "nurburgring" && layout is "gp" or "grandprix" or "nurburgringgp" or "gpstrecke" or "gpf1" or "gpcircuit");
    }

    public static bool Eligible(SessionInfo info) =>
        info.Game == Wire.Evo && IsGrandPrix(info) && IsGt3(info.Car);

    public static ChallengeEntry Entry(CaptureMode mode, Run? run, Phase phase, bool recording,
        SessionInfo? current, string? source)
    {
        if (mode != CaptureMode.Practice) return ChallengeEntry.Isolated;
        if (phase is Phase.Waiting or Phase.Disconnected) return ChallengeEntry.Waiting;
        if (!recording || phase is not (Phase.Live or Phase.Paused) || run == null ||
            run.Info != current || run.Source != source || run.EndMs != null) return ChallengeEntry.NoSignal;
        if (run.Source != Wire.Evo || run.Info.Game != Wire.Evo) return ChallengeEntry.WrongSource;
        if (!IsGrandPrix(run.Info)) return ChallengeEntry.WrongLayout;
        if (!IsGt3(run.Info.Car)) return ChallengeEntry.WrongCar;
        return run.Challenge && run.Mode == CaptureMode.Practice ? ChallengeEntry.Active : ChallengeEntry.Practice;
    }
}

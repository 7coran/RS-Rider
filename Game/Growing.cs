using Sapien.Engine;

namespace Rider.Game;

/// <summary>What the wind moves in the finished level, known by its pictures: the leaves of trees, and (less) what grows on the ground and up the walls.</summary>
static class Growing
{
    const string Leaves = """
        e3858e21c79eee20 93aa35ab1b754b90 17322d2c86569888 eddc8f7eb9e82152 2675ad9fd0528b20 5a8fbd12bc2d6e3e eedbea01a7a0e66a de1aadc73a7cdc49 6dcf585db66a1d09
        f85e1c3e45610db6 56c69a878c96239e eb9fb50392fd7aae 39ebdc86bc851488 746d922a33cd0b5a 183ecbd32d497921 b00a617964578771 d6ae92712c526c20 180b12934b3349ac
        337b01a9b3302e08 0529695ed8a2f8b3 0732e8c1992266cb f8a0534215fac3e6 bbe732607dc28a1c 8569567522f1693e f3e4e76f8457e1b1 c614c3df89b88155 bc2a12ef60a4608c
        3e58a859e8a533c3 7cd39933b83c7040 b3371bace97c009f 3960f61c7b0fd9b1 56f8efc001db2549 32aeb49e2cd412b1 92ba642f63af25fe b378adcc83469e7d 67493e41695d194a
        e154305d5f4a4617
        """;
    const string Plants = """
        9902730119422f75 70b8ca7863ee341a 2b3e63b2feaa9b4d 616ad22d1eb039b1 706b3c071c970d38 71c37ff9405b43a7 ddd2970e67077c07 5b87962511855165 951d0f670690a54b
        9422bf90d46f2dc5 ffcc5c3a3205fb70 daa0c8c654ee244f a8fa8c44b39a842b 21ceb94939acb395 506a7fe03d76a987 dfaa79e262816f91 b70be95880bf75d1 0496ff749ab27911
        1238d7a3ab35a7d9 ec87bf387ca1cab1 d0a9f3c4457fe94b 7eb7d6428b7d70c4 35cf60abb4d8079e 0f94ccba5bb1d602 de88eef5d4a2e26b bd72c81d45400670 7508c16828738173
        f29d093b366f40f6 cde549fd0494bcc8 958dfa2a50b8a8dc fb82be92147d8920 90635c6ed08b4024 759786ee0587a4ba 49a4b7a05565f231 db84b25f9405a226 4b9998e4ec002664
        44de46bfcef6ff4d b7cc3cc96ae82355 302e07a1e1c70796 ebbf6bfddf74050b ad8e6d418241f91f 26cbaf4699142826 adc99c12f4b356af 26ef1b578c0fe1e5 662ea6b026a7b080
        a6f9e36cc41a7bc5 b03b4c164aad708c 9c32281073b15575 522272110445d7be 4d2fd196aeff47b5 e1e5cdb10bdd2915 53beea0e6d483fe5 a0cbfa9c42cef5a2 b69881108dad8ba1
        beaaeebaf6289429 5bb49f97fb5e1386 2ea1190969822556 10c8da27ce4a07e9 666e23fbaffe4070 c522285ee01f9efe c8db16da8cead41e d0fdc5a1eca93765
        """;

    static readonly HashSet<string> s_all = [.. (Leaves + " " + Plants).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)];
    /// <summary>Whether something painted with this picture is a leaf or a plant.</summary>
    public static bool Is(string? picture) => picture != null && s_all.Contains(picture);

    /// <summary>Before the level's materials are made.</summary>
    public static void Tell(Scene scene)
    {
        foreach (string p in Leaves.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) scene.Blows[p] = true;
        foreach (string p in Plants.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) scene.Blows[p] = false;
    }
}

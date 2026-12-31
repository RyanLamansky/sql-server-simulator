using System.Collections.Frozen;
using System.Text;

namespace SqlServerSimulator;

internal abstract partial class Collation
{
    /// <summary>
    /// The body of the <c>varchar</c> data of the <c>SQL_</c> names over code
    /// pages 1, 850 and 437, the simulator's default collation among them: a SQL
    /// sort order, which weighs each character of the code page by itself where
    /// the names' <c>nvarchar</c> data weighs as a Windows name's
    /// (<see cref="WindowsCollation"/>). A hyphen is a character like any other
    /// there (<c>'coop'</c> &gt; <c>'co-op'</c>), CHAR(0) the lowest of them, and
    /// only æ, Æ and ß are two letters, the last above every accent (probed
    /// 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal sealed class SortOrderCollation : Collation
    {
        // Dense ranks indexed by CP1252 byte (0..255; byte 0 ranks 0, below every other). The
        // "Primary" arrays come from the accent-insensitive CI_AI form (so
        // accent variants of a base letter share a rank); the "Secondary"
        // arrays from the accent-sensitive CI_AS form (the within-base-letter
        // tie-break). Both fold case. Probe-extracted on SQL Server 2025.
        // One hand-adjustment: the legacy varchar CI_AI collation classifies
        // cedilla (Ç/ç, 0xC7/0xE7) as a distinct primary letter, but its CI_AS
        // *sort* folds it onto c at the primary level (probe-confirmed:
        // 'Çm' < 'cn'), so those two entries are pinned to c's primary rank
        // (145) rather than the raw CI_AI value (146). nvarchar already folds
        // cedilla in its CI_AI table, so its arrays are untouched.
        private static ReadOnlySpan<byte> VarcharPrimaryByteRank =>
        [
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31,
            32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47,
            132, 133, 134, 135, 136, 137, 138, 139, 140, 141, 48, 49, 50, 51, 52, 53,
            54, 142, 144, 145, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158,
            159, 160, 161, 162, 164, 165, 166, 167, 168, 169, 170, 55, 56, 57, 58, 59,
            60, 142, 144, 145, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158,
            159, 160, 161, 162, 164, 165, 166, 167, 168, 169, 170, 61, 62, 63, 64, 65,
            66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81,
            82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97,
            98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113,
            114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129,
            142, 142, 142, 142, 142, 142, 143, 145, 148, 148, 148, 148, 152, 152, 152, 152,
            171, 157, 158, 158, 158, 158, 158, 130, 158, 165, 165, 165, 165, 169, 172, 163,
            142, 142, 142, 142, 142, 142, 143, 145, 148, 148, 148, 148, 152, 152, 152, 152,
            171, 157, 158, 158, 158, 158, 158, 131, 158, 165, 165, 165, 165, 169, 172, 169,
        ];

        private static ReadOnlySpan<byte> VarcharSecondaryByteRank =>
        [
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31,
            32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47,
            132, 133, 134, 135, 136, 137, 138, 139, 140, 141, 48, 49, 50, 51, 52, 53,
            54, 142, 150, 151, 153, 154, 159, 160, 161, 162, 167, 168, 169, 170, 171, 173,
            180, 181, 182, 183, 185, 186, 191, 192, 193, 194, 197, 55, 56, 57, 58, 59,
            60, 142, 150, 151, 153, 154, 159, 160, 161, 162, 167, 168, 169, 170, 171, 173,
            180, 181, 182, 183, 185, 186, 191, 192, 193, 194, 197, 61, 62, 63, 64, 65,
            66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81,
            82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97,
            98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113,
            114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129,
            143, 144, 145, 146, 147, 148, 149, 152, 155, 156, 157, 158, 163, 164, 165, 166,
            198, 172, 174, 175, 176, 177, 178, 130, 179, 187, 188, 189, 190, 195, 199, 184,
            143, 144, 145, 146, 147, 148, 149, 152, 155, 156, 157, 158, 163, 164, 165, 166,
            198, 172, 174, 175, 176, 177, 178, 131, 179, 187, 188, 189, 190, 195, 199, 196,
        ];

        // Sort order 51 (SQL_Latin1_General_CP1_CS_AS): the dense rank of CHAR(n) + 'a',
        // which orders a case pair uppercase first — its case level.
        private static ReadOnlySpan<ushort> SortOrder51ByteRank =>
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
            133, 134, 135, 136, 137, 138, 139, 140, 141, 142, 49, 50, 51, 52, 53, 54,
            55, 143, 159, 161, 165, 167, 177, 179, 181, 183, 193, 195, 197, 199, 201, 205,
            219, 221, 223, 225, 228, 230, 240, 242, 244, 246, 251, 56, 57, 58, 59, 60,
            61, 144, 160, 162, 166, 168, 178, 180, 182, 184, 194, 196, 198, 200, 202, 206,
            220, 222, 224, 226, 229, 231, 241, 243, 245, 247, 252, 62, 63, 64, 65, 66,
            67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 82,
            83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97, 98,
            99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114,
            115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130,
            145, 147, 149, 151, 153, 155, 157, 163, 169, 171, 173, 175, 185, 187, 189, 191,
            253, 203, 207, 209, 211, 213, 215, 131, 217, 232, 234, 236, 238, 248, 255, 227,
            146, 148, 150, 152, 154, 156, 158, 164, 170, 172, 174, 176, 186, 188, 190, 192,
            254, 204, 208, 210, 212, 214, 216, 132, 218, 233, 235, 237, 239, 249, 256, 250,
        ];

        // Sort order 54 (SQL_Latin1_General_CP1_CI_AI): the same rank, which folds
        // accents but holds the cedilla apart — its second level.
        private static ReadOnlySpan<ushort> SortOrder54ByteRank =>
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
            133, 134, 135, 136, 137, 138, 139, 140, 141, 142, 49, 50, 51, 52, 53, 54,
            55, 143, 145, 146, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 159,
            160, 161, 162, 163, 165, 166, 167, 168, 169, 170, 171, 56, 57, 58, 59, 60,
            61, 143, 145, 146, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 159,
            160, 161, 162, 163, 165, 166, 167, 168, 169, 170, 171, 62, 63, 64, 65, 66,
            67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 82,
            83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97, 98,
            99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114,
            115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130,
            143, 143, 143, 143, 143, 143, 144, 147, 149, 149, 149, 149, 153, 153, 153, 153,
            172, 158, 159, 159, 159, 159, 159, 131, 159, 166, 166, 166, 166, 170, 173, 164,
            143, 143, 143, 143, 143, 143, 144, 147, 149, 149, 149, 149, 153, 153, 153, 153,
            172, 158, 159, 159, 159, 159, 159, 132, 159, 166, 166, 166, 166, 170, 173, 170,
        ];

        // The code page 850 and 437 names' varchar sort orders: the dense rank of
        // each byte's character + 'a' under the name's _CI_AI, _CI_AS and _CS_AS
        // forms (probed 2026-10-02 against SQL Server 2025), which fold the
        // cedilla onto c at their letters as 52's adjusted rank does.
        private static ReadOnlySpan<ushort> CodePage850CiAiByteRank =>
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
            132, 133, 134, 135, 136, 137, 138, 139, 140, 141, 49, 50, 51, 52, 53, 54,
            55, 142, 144, 145, 146, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157,
            158, 159, 160, 161, 163, 164, 165, 166, 167, 168, 169, 56, 57, 58, 59, 60,
            61, 142, 144, 145, 146, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157,
            158, 159, 160, 161, 163, 164, 165, 166, 167, 168, 169, 62, 63, 64, 65, 66,
            145, 164, 147, 142, 142, 142, 142, 145, 147, 147, 147, 151, 151, 151, 142, 142,
            147, 143, 143, 157, 157, 157, 164, 164, 168, 157, 164, 157, 67, 157, 68, 69,
            142, 151, 157, 164, 156, 156, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79,
            80, 81, 82, 83, 84, 142, 142, 142, 85, 86, 87, 88, 89, 90, 91, 92,
            93, 94, 95, 96, 97, 98, 142, 142, 99, 100, 101, 102, 103, 104, 105, 106,
            170, 170, 147, 147, 147, 151, 151, 151, 151, 107, 108, 109, 110, 111, 151, 112,
            157, 162, 157, 157, 157, 157, 113, 171, 171, 164, 164, 164, 168, 168, 114, 115,
            116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131,
        ];

        private static ReadOnlySpan<ushort> CodePage850CiAsByteRank =>
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
            132, 133, 134, 135, 136, 137, 138, 139, 140, 141, 49, 50, 51, 52, 53, 54,
            55, 142, 150, 151, 153, 154, 159, 160, 161, 162, 168, 169, 170, 171, 172, 174,
            181, 182, 183, 184, 186, 187, 192, 193, 194, 195, 198, 56, 57, 58, 59, 60,
            61, 142, 150, 151, 153, 154, 159, 160, 161, 162, 168, 169, 170, 171, 172, 174,
            181, 182, 183, 184, 186, 187, 192, 193, 194, 195, 198, 62, 63, 64, 65, 66,
            152, 191, 156, 145, 147, 143, 148, 152, 157, 158, 155, 166, 165, 163, 147, 148,
            156, 149, 149, 177, 179, 175, 190, 188, 197, 179, 191, 180, 67, 180, 68, 69,
            144, 164, 176, 189, 173, 173, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79,
            80, 81, 82, 83, 84, 144, 145, 143, 85, 86, 87, 88, 89, 90, 91, 92,
            93, 94, 95, 96, 97, 98, 146, 146, 99, 100, 101, 102, 103, 104, 105, 106,
            199, 199, 157, 158, 155, 167, 164, 165, 166, 107, 108, 109, 110, 111, 163, 112,
            176, 185, 177, 175, 178, 178, 113, 200, 200, 189, 190, 188, 196, 196, 114, 115,
            116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131,
        ];

        private static ReadOnlySpan<ushort> CodePage850CsAsByteRank =>
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
            132, 133, 134, 135, 136, 137, 138, 139, 140, 141, 49, 50, 51, 52, 53, 54,
            55, 142, 158, 160, 164, 166, 176, 178, 180, 182, 193, 195, 197, 199, 201, 205,
            219, 221, 223, 225, 228, 230, 240, 242, 244, 246, 251, 56, 57, 58, 59, 60,
            61, 143, 159, 161, 165, 167, 177, 179, 181, 183, 194, 196, 198, 200, 202, 206,
            220, 222, 224, 226, 229, 231, 241, 243, 245, 247, 252, 62, 63, 64, 65, 66,
            162, 239, 171, 149, 153, 145, 155, 163, 173, 175, 169, 191, 189, 185, 152, 154,
            170, 157, 156, 212, 216, 208, 237, 233, 250, 215, 238, 218, 67, 217, 68, 69,
            147, 187, 210, 235, 204, 203, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79,
            80, 81, 82, 83, 84, 146, 148, 144, 85, 86, 87, 88, 89, 90, 91, 92,
            93, 94, 95, 96, 97, 98, 151, 150, 99, 100, 101, 102, 103, 104, 105, 106,
            254, 253, 172, 174, 168, 192, 186, 188, 190, 107, 108, 109, 110, 111, 184, 112,
            209, 227, 211, 207, 214, 213, 113, 255, 256, 234, 236, 232, 249, 248, 114, 115,
            116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131,
        ];

        private static ReadOnlySpan<ushort> CodePage437CiAiByteRank =>
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
            149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 49, 50, 51, 52, 53, 54,
            55, 159, 161, 162, 163, 164, 165, 166, 167, 168, 169, 170, 171, 172, 173, 174,
            175, 176, 177, 178, 179, 180, 181, 182, 183, 184, 185, 56, 57, 58, 59, 60,
            61, 159, 161, 162, 163, 164, 165, 166, 167, 168, 169, 170, 171, 172, 173, 174,
            175, 176, 177, 178, 179, 180, 181, 182, 183, 184, 185, 62, 63, 64, 65, 66,
            162, 180, 164, 159, 159, 159, 159, 162, 164, 164, 164, 168, 168, 168, 159, 159,
            164, 160, 160, 174, 174, 174, 180, 180, 184, 174, 180, 67, 68, 69, 70, 71,
            159, 168, 174, 180, 173, 173, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81,
            82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97,
            98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113,
            114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129,
            186, 187, 188, 189, 190, 190, 191, 192, 193, 194, 195, 196, 130, 131, 197, 132,
            133, 134, 135, 136, 137, 138, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148,
        ];

        private static ReadOnlySpan<ushort> CodePage437CiAsByteRank =>
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
            149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 49, 50, 51, 52, 53, 54,
            55, 159, 166, 167, 169, 170, 175, 176, 177, 178, 183, 184, 185, 186, 187, 189,
            194, 195, 196, 197, 198, 199, 204, 205, 206, 207, 209, 56, 57, 58, 59, 60,
            61, 159, 166, 167, 169, 170, 175, 176, 177, 178, 183, 184, 185, 186, 187, 189,
            194, 195, 196, 197, 198, 199, 204, 205, 206, 207, 209, 62, 63, 64, 65, 66,
            168, 203, 172, 162, 163, 160, 164, 168, 173, 174, 171, 182, 181, 179, 163, 164,
            172, 165, 165, 192, 193, 190, 202, 200, 208, 193, 203, 67, 68, 69, 70, 71,
            161, 180, 191, 201, 188, 188, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81,
            82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97,
            98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113,
            114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129,
            210, 211, 212, 213, 214, 214, 215, 216, 217, 218, 219, 220, 130, 131, 221, 132,
            133, 134, 135, 136, 137, 138, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148,
        ];

        private static ReadOnlySpan<ushort> CodePage437CsAsByteRank =>
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
            149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 49, 50, 51, 52, 53, 54,
            55, 159, 170, 172, 176, 178, 185, 187, 189, 191, 197, 199, 201, 203, 205, 209,
            216, 218, 220, 222, 224, 226, 233, 235, 237, 239, 242, 56, 57, 58, 59, 60,
            61, 160, 171, 173, 177, 179, 186, 188, 190, 192, 198, 200, 202, 204, 206, 210,
            217, 219, 221, 223, 225, 227, 234, 236, 238, 240, 243, 62, 63, 64, 65, 66,
            174, 232, 182, 163, 165, 161, 167, 175, 183, 184, 180, 196, 195, 193, 164, 166,
            181, 169, 168, 213, 215, 211, 230, 228, 241, 214, 231, 67, 68, 69, 70, 71,
            162, 194, 212, 229, 208, 207, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81,
            82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97,
            98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113,
            114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129,
            244, 245, 246, 247, 248, 249, 250, 251, 252, 253, 254, 255, 130, 131, 256, 132,
            133, 134, 135, 136, 137, 138, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148,
        ];

        private static readonly FrozenDictionary<char, string> sortOrder52Expansion = new Dictionary<char, string>
        {
            { 'æ', "ae" }, { 'Æ', "AE" }, { 'ß', "ss" },
        }.ToFrozenDictionary();

        // Code page 437's byte 0xE1 is a single letter of its own sort order.
        private static readonly FrozenDictionary<char, string> codePage437Expansion = new Dictionary<char, string>
        {
            { 'æ', "ae" }, { 'Æ', "AE" },
        }.ToFrozenDictionary();

        // The SQL names' varchar sort orders share sort order 52's letters
        // (the accent-folded rank, the cedilla folded onto c) and its
        // ligatures, and differ in what follows them (probed 2026-10-02
        // against SQL Server 2025): 52 weighs the accents, 51 the accents and
        // then the case, uppercase first, and 54 only the cedilla. The Pref
        // name's 53 is 52 with uppercase preferred in a sort's final tiebreak.
        private static readonly SortOrder sortOrder52 = new(1252, VarcharPrimaryByteRank, VarcharSecondaryByteRank, default, sortOrder52Expansion);

        private static readonly SortOrder sortOrder51 = new(1252, VarcharPrimaryByteRank, VarcharSecondaryByteRank, SortOrder51ByteRank, sortOrder52Expansion);

        private static readonly SortOrder sortOrder54 = new(1252, VarcharPrimaryByteRank, SortOrder54ByteRank, default, sortOrder52Expansion);

        // Code pages 850 and 437 follow the same shapes: _CS_AS weighs its full
        // case rank as 51 does, _CI_AS its accents as 52 does, and _CI_AI its
        // letters alone.
        private static readonly SortOrder codePage850CsAs = new(850, CodePage850CiAiByteRank, CodePage850CiAsByteRank, CodePage850CsAsByteRank, sortOrder52Expansion);

        private static readonly SortOrder codePage850CiAs = new(850, CodePage850CiAiByteRank, CodePage850CiAsByteRank, default, sortOrder52Expansion);

        private static readonly SortOrder codePage850CiAi = new(850, CodePage850CiAiByteRank, CodePage850CiAiByteRank, default, sortOrder52Expansion);

        private static readonly SortOrder codePage437CsAs = new(437, CodePage437CiAiByteRank, CodePage437CiAsByteRank, CodePage437CsAsByteRank, codePage437Expansion);

        private static readonly SortOrder codePage437CiAs = new(437, CodePage437CiAiByteRank, CodePage437CiAsByteRank, default, codePage437Expansion);

        private static readonly SortOrder codePage437CiAi = new(437, CodePage437CiAiByteRank, CodePage437CiAiByteRank, default, codePage437Expansion);

        private readonly WindowsCollation unicode;

        private readonly SortOrder order;

        // Whether case weighs, and whether a sort's final tiebreak has capitals
        // first.
        private readonly bool caseSensitive;

        private readonly bool prefersUppercase;

        private SortOrderCollation(WindowsCollation unicode, SortOrder order, bool caseSensitive, bool prefersUppercase)
        {
            this.unicode = unicode;
            this.order = order;
            this.caseSensitive = caseSensitive;
            this.prefersUppercase = prefersUppercase;
        }

        /// <summary>The body of a name's <c>varchar</c> data, null for a name whose sort order isn't here.</summary>
        internal static SortOrderCollation? For(WindowsCollation unicode) =>
            SortOrderFor(unicode.Name) is var (order, caseLevel, prefersUppercase) ? new(unicode, order, caseLevel, prefersUppercase) : null;

        // The varchar sort order of a SQL name, with whether it weighs a case
        // level and prefers uppercase in a sort's final tiebreak.
        private static (SortOrder Table, bool CaseLevel, bool PrefersUppercase)? SortOrderFor(string name)
        {
            Span<char> folded = stackalloc char[name.Length];
            _ = name.AsSpan().ToUpperInvariant(folded);
            return folded switch
            {
                "SQL_LATIN1_GENERAL_CP1_CI_AI" => (sortOrder54, false, false),
                "SQL_LATIN1_GENERAL_CP1_CI_AS" => (sortOrder52, false, false),
                "SQL_LATIN1_GENERAL_CP1_CS_AS" => (sortOrder51, true, false),
                "SQL_LATIN1_GENERAL_CP437_CI_AI" => (codePage437CiAi, false, false),
                "SQL_LATIN1_GENERAL_CP437_CI_AS" => (codePage437CiAs, false, false),
                "SQL_LATIN1_GENERAL_CP437_CS_AS" => (codePage437CsAs, true, false),
                "SQL_LATIN1_GENERAL_CP850_CI_AI" => (codePage850CiAi, false, false),
                "SQL_LATIN1_GENERAL_CP850_CI_AS" => (codePage850CiAs, false, false),
                "SQL_LATIN1_GENERAL_CP850_CS_AS" => (codePage850CsAs, true, false),
                "SQL_LATIN1_GENERAL_PREF_CP1_CI_AS" => (sortOrder52, false, true),
                "SQL_LATIN1_GENERAL_PREF_CP437_CI_AS" => (codePage437CiAs, false, true),
                "SQL_LATIN1_GENERAL_PREF_CP850_CI_AS" => (codePage850CiAs, false, true),
                _ => null,
            };
        }

        public override string Name => this.unicode.Name;

        public override string Description => this.unicode.Description;

        public override bool CaseSensitive => this.caseSensitive;

        internal override bool IgnoresAccents => this.unicode.IgnoresAccents;

        internal override int AnsiCodePage => this.unicode.AnsiCodePage;

        internal override bool IsSupplementaryCharacterAware => this.unicode.IsSupplementaryCharacterAware;

        internal override SurrogateMatching SurrogateMatching => this.unicode.SurrogateMatching;

        internal override WeightlessCharacters? Weightless => this.unicode.Weightless;

        internal override Encoding StorageEncoding => this.unicode.StorageEncoding;

        internal override bool WeightsNul => true;

        internal override bool SortsAsciiPrefixesTogether => true;

        internal override bool SortsPrintableAsciiPrefixesTogether => true;

        internal override int PreferenceCompare(string x, string y) => this.prefersUppercase ? UppercaseFirst(x, y) : 0;

        /// <summary>Whether this is sort order 52 (or the Pref name's 53, which weighs alike).</summary>
        internal bool UsesSortOrder52 => ReferenceEquals(this.order, sortOrder52);

        public override int Compare(string? x, string? y) =>
            x is null ? (y is null ? 0 : -1)
            : y is null ? 1
            : this.CompareWeights(x, y);

        public override bool Equals(string? x, string? y) =>
            x is null
                ? y is null
                : y is not null && (string.Equals(x, y, StringComparison.Ordinal) || this.CompareWeights(x, y) == 0);

        // The letters, then the accents, or the case where the name weighs that,
        // whose rank has the accents in it: 'AÉ' < 'ae' and 'Eé' < 'eE'; and last
        // a ligature above its letters, 'ae' < 'æ' (probed 2026-10-02 against SQL
        // Server 2025).
        private int CompareWeights(string x, string y)
        {
            var first = new Cursor(x, this.order);
            var second = new Cursor(y, this.order);
            int lower = 0, ligature = 0;
            while (true)
            {
                var (hasX, hasY) = (first.MoveNext(), second.MoveNext());
                if (!hasX && !hasY)
                    return lower != 0 ? lower : ligature;
                var a = hasX ? first.Weight : this.order.Space;
                var b = hasY ? second.Weight : this.order.Space;
                if (a.Letter != b.Letter)
                    return a.Letter < b.Letter ? -1 : 1;
                if (lower == 0)
                    lower = this.caseSensitive ? a.Case.CompareTo(b.Case) : a.Accent.CompareTo(b.Accent);
                if (ligature == 0)
                    ligature = a.InLigature.CompareTo(b.InLigature);
            }
        }

        public override int GetHashCode(string obj)
        {
            var cursor = new Cursor(obj, this.order);
            var hash = new HashCode();
            var spaces = 0;
            while (cursor.MoveNext())
            {
                if (cursor.Weight.Letter == this.order.Space.Letter)
                {
                    spaces++;
                    continue;
                }
                for (; spaces > 0; spaces--)
                    hash.Add(this.order.Space.Letter);
                hash.Add(cursor.Weight.Letter);
                hash.Add(cursor.Weight.Accent);
            }
            return hash.ToHashCode();
        }

        internal override long OrderHead(string text)
        {
            const int Weighed = 4;
            var head = 0L;
            for (var i = 0; i < Weighed; i++)
            {
                var weight = this.order.Space;
                if (i < text.Length)
                {
                    if (this.order.LettersOf(text[i]) is not null)
                        return Storage.SqlValue.NoOrderHead;
                    weight = this.order[text[i]];
                    if (weight.Letter > short.MaxValue)
                        return Storage.SqlValue.NoOrderHead;
                }
                head = (head << 15) | (uint)weight.Letter;
            }
            return head;
        }

        internal override int TableMatch(ReadOnlySpan<char> subject, ReadOnlySpan<char> run, bool anchored)
        {
            var target = new Cursor(run, this.order);
            var have = new Cursor(subject, this.order);
            var end = 0;
            while (target.MoveNext())
            {
                if (!have.MoveNext())
                    return -1;
                var (a, b) = (target.Weight, have.Weight);
                if (a.Letter != b.Letter || (this.caseSensitive ? a.Case != b.Case : a.Accent != b.Accent) || a.InLigature != b.InLigature)
                    return -1;
                end = have.End;
            }
            return have.MoveNext() && have.End == end ? -1 : end;
        }

        internal override bool MayMatchAt(ReadOnlySpan<char> subject, ReadOnlySpan<char> run) =>
            subject.IsEmpty || run.IsEmpty || this.order.LettersOf(subject[0]) is not null || this.order.LettersOf(run[0]) is not null
                || this.order[subject[0]].Letter == this.order[run[0]].Letter;

        internal override bool DiffersByCaseOrWidth(char a, char b) => this.unicode.DiffersByCaseOrWidth(a, b);

        private readonly struct Weight(int letter, int accent, int letterCase, bool inLigature = false)
        {
            public readonly int Letter = letter;
            public readonly int Accent = accent;
            public readonly int Case = letterCase;
            public readonly bool InLigature = inLigature;
        }

        /// <summary>A sort order: what each character of its code page weighs.</summary>
        private sealed class SortOrder
        {
            private const int Direct = 0x100;

            private readonly Weight[] direct = new Weight[Direct];

            private readonly FrozenDictionary<char, Weight> others;

            private readonly FrozenDictionary<char, string> ligatures;

            public readonly Weight Space;

            // Each rank by the code page's byte; a sort order with no case level
            // passes none for it. The bytes 0x80 to 0x9F of code page 1252 are
            // characters from all over the BMP.
            public SortOrder(int codePage, ReadOnlySpan<byte> letters, ReadOnlySpan<byte> accents, ReadOnlySpan<ushort> cases, FrozenDictionary<char, string> ligatures)
                : this(codePage, Widen(letters), Widen(accents), cases, ligatures)
            {
            }

            public SortOrder(int codePage, ReadOnlySpan<byte> letters, ReadOnlySpan<ushort> accents, ReadOnlySpan<ushort> cases, FrozenDictionary<char, string> ligatures)
                : this(codePage, Widen(letters), accents, cases, ligatures)
            {
            }

            public SortOrder(int codePage, ReadOnlySpan<ushort> letters, ReadOnlySpan<ushort> accents, ReadOnlySpan<ushort> cases, FrozenDictionary<char, string> ligatures)
            {
                this.ligatures = ligatures;
                var encoding = AnsiEncoding(codePage);
                var others = new Dictionary<char, Weight>();
                // What the code page doesn't have is in no such data.
                for (var c = 0; c < Direct; c++)
                    this.direct[c] = new(char.MaxValue + c, 0, 0);
                Span<byte> one = stackalloc byte[1];
                for (var b = 0; b < letters.Length; b++)
                {
                    one[0] = (byte)b;
                    var c = encoding.GetString(one)[0];
                    var weight = new Weight(letters[b], accents[b], cases.IsEmpty ? 0 : cases[b]);
                    if (c < Direct)
                        this.direct[c] = weight;
                    else
                        others[c] = weight;
                }
                this.others = others.ToFrozenDictionary();
                this.Space = this.direct[' '];
            }

            public Weight this[char c] => c < Direct ? this.direct[c] : this.others.TryGetValue(c, out var weight) ? weight : new(char.MaxValue + c, 0, 0);

            public string? LettersOf(char c) => c < 'Æ' ? null : this.ligatures.GetValueOrDefault(c);

            private static ReadOnlySpan<ushort> Widen(ReadOnlySpan<byte> bytes)
            {
                var widened = new ushort[bytes.Length];
                for (var i = 0; i < bytes.Length; i++)
                    widened[i] = bytes[i];
                return widened;
            }
        }

        private ref struct Cursor(ReadOnlySpan<char> text, SortOrder order)
        {
            private readonly ReadOnlySpan<char> text = text;

            private readonly SortOrder order = order;

            private string? letters;

            private int letter;

            internal Weight Weight;

            /// <summary>Where the text goes on past the element's character.</summary>
            internal int End;

            internal bool MoveNext()
            {
                if (this.letters is null)
                {
                    if (this.End == this.text.Length)
                        return false;
                    var c = this.text[this.End++];
                    this.letters = this.order.LettersOf(c);
                    if (this.letters is null)
                    {
                        this.Weight = this.order[c];
                        return true;
                    }
                    this.letter = 0;
                }

                // A ligature's last letter weighs above every accent, on the case
                // rank too: 'sš' < 'ß', 'aË' < 'æ', 'AÉ' < 'Æ', while 'æ' < 'àe' on
                // the first letter (probed 2026-10-02 against SQL Server 2025).
                var weight = this.order[this.letters[this.letter++]];
                var isLast = this.letter == this.letters.Length;
                this.Weight = new(weight.Letter, isLast ? int.MaxValue : weight.Accent, isLast ? int.MaxValue : weight.Case, inLigature: true);
                if (isLast)
                    this.letters = null;
                return true;
            }
        }
    }
}

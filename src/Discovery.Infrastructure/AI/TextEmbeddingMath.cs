using System.Globalization;
using System.Numerics;
using System.Text;

namespace Discovery.Infrastructure.AI;

public static class TextEmbeddingMath
{
    public const int Dimensions = 512;

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "o", "as", "os", "um", "uma", "uns", "umas", "de", "do", "da", "dos", "das",
        "em", "no", "na", "nos", "nas", "para", "por", "com", "sem", "sobre", "entre",
        "que", "qual", "quais", "quero", "preciso", "indique", "tem", "voces", "voce",
        "the", "and", "for", "with", "without", "that", "this", "what", "which", "need",
        "want", "have", "does", "e", "ou", "se", "ao", "aos", "ate", "mais", "menos",
        "como", "ser", "esta", "este", "esse", "essa", "pelo", "pela", "me", "meu", "minha"
    };

    public static IReadOnlyList<string> Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var normalized = RemoveDiacritics(text.ToLowerInvariant());
        var tokens = new List<string>();
        var current = new StringBuilder();

        foreach (var ch in normalized)
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
            }
            else if (current.Length > 0)
            {
                AddIfValid(tokens, current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            AddIfValid(tokens, current.ToString());
        }

        return tokens;
    }

    public static float[] ComputeEmbedding(string text)
    {
        var vector = new float[Dimensions];
        var tokens = Tokenize(text);
        if (tokens.Count == 0)
        {
            return vector;
        }

        foreach (var token in tokens)
        {
            // Unigram feature
            AddFeature(vector, $"u:{token}", 1.5f);

            // Light stem prefix (helps PT-BR singular/plural & gender variants)
            if (token.Length >= 5)
            {
                AddFeature(vector, $"s:{token[..Math.Min(token.Length, 5)]}", 0.7f);
            }

            // Character 3-grams for partial spec/unit matching (e.g. "90w", "4k", "usb")
            if (token.Length >= 3)
            {
                for (var i = 0; i <= token.Length - 3; i++)
                {
                    AddFeature(vector, $"c:{token.AsSpan(i, 3)}", 0.35f);
                }
            }
        }

        // Adjacent token bigrams capture multi-word concepts ("cancelamento ruido", "usb c", "ajuste altura")
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            AddFeature(vector, $"b:{tokens[i]}_{tokens[i + 1]}", 1.1f);
        }

        NormalizeInPlace(vector);
        return vector;
    }

    public static double CosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var length = Math.Min(a.Length, b.Length);
        if (length == 0)
        {
            return 0d;
        }

        double dot = 0;
        double normA = 0;
        double normB = 0;

        for (var i = 0; i < length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        if (normA <= 1e-12 || normB <= 1e-12)
        {
            return 0d;
        }

        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }

    public static string RemoveDiacritics(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(ch);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static void AddIfValid(List<string> tokens, string token)
    {
        if (token.Length >= 2 && !StopWords.Contains(token))
        {
            tokens.Add(token);
        }
    }

    private static void AddFeature(float[] vector, string feature, float weight)
    {
        var hash = Fnv1a(feature);
        var index = (int)(hash % Dimensions);
        var sign = ((hash >> 31) & 1) == 0 ? 1f : -1f;
        vector[index] += sign * weight;
    }

    private static uint Fnv1a(string text)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (var ch in text)
            {
                hash ^= ch;
                hash *= 16777619;
            }
            return hash;
        }
    }

    private static void NormalizeInPlace(float[] vector)
    {
        double sumSquares = 0;
        foreach (var v in vector)
        {
            sumSquares += v * v;
        }

        if (sumSquares <= 1e-12)
        {
            return;
        }

        var invNorm = (float)(1.0 / Math.Sqrt(sumSquares));
        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] *= invNorm;
        }
    }
}

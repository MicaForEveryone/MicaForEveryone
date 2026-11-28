using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Windows.ApplicationModel;

namespace MicaForEveryone.App.Helpers;

static class FeatureTokenGenerator
{
    static FrozenDictionary<string, string> LimitedAccessFeaturesMap = new Dictionary<string, string>()
    {
        ["com.microsoft.windows.acceleratedlaunch.1"] = "55f4706b-a08e-4bf3-9af7-8268cf206148"
    }.ToFrozenDictionary();

    public static string GenerateTokenFromFeatureId(string featureId)
        => GenerateFeatureToken(featureId, LimitedAccessFeaturesMap[featureId], Package.Current.Id.FamilyName);

    public static string GenerateAttestation(string featureId)
        => $"{Package.Current.Id.PublisherId} has registered their use of {featureId} with Microsoft and agrees to the terms of use.";

    private static string GenerateFeatureToken(string featureId, string featureKey, string packageIdentity)
    {
        var fullBytes = Encoding.UTF8.GetBytes($"{featureId}!{featureKey}!{packageIdentity}");
        Span<byte> tokenBytes = stackalloc byte[32];
        SHA256.HashData(fullBytes, tokenBytes);

        return Convert.ToBase64String(tokenBytes[..16]);
    }
}
namespace Jarvis.Core;

/// <summary>
/// Le projet Supabase de Jarvis. Ces deux valeurs sont publiques (l'adresse du
/// projet et sa clé « anon »), mais elles appartiennent au distributeur de
/// l'application : elles sont donc fixées ici, une fois, et l'élève n'a jamais
/// à les coller. Il ne voit qu'un bouton « Se connecter avec Google ».
///
/// À remplir après avoir créé le projet (Supabase → Project Settings → API) et
/// activé le fournisseur Google (Authentication → Providers → Google) :
///   BuiltUrl    : https://abcdefgh.supabase.co
///   BuiltAnonKey: la clé « anon public »
/// Il faut aussi exécuter supabase/schema.sql et autoriser les adresses de
/// retour locales (Authentication → URL Configuration → Redirect URLs) :
///   http://127.0.0.1:43117/callback/**  … jusqu'à 43122.
///
/// Les variables d'environnement JARVIS_SUPABASE_URL et
/// JARVIS_SUPABASE_ANON_KEY prennent le dessus : elles servent aux tests et au
/// développement, sans jamais toucher à la version distribuée.
/// </summary>
public static class SupabaseProject
{
    private const string BuiltUrl = "";

    private const string BuiltAnonKey = "";

    public static string Url => Read("JARVIS_SUPABASE_URL", BuiltUrl);

    public static string AnonKey => Read("JARVIS_SUPABASE_ANON_KEY", BuiltAnonKey);

    public static bool Configured => Url.Length > 0 && AnonKey.Length > 0;

    private static string Read(string name, string fallback) =>
        (Environment.GetEnvironmentVariable(name) ?? fallback).Trim();
}

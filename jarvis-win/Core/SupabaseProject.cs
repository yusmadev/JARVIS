namespace Jarvis.Core;

/// <summary>
/// Le projet Supabase de Jarvis. Ces deux valeurs sont publiques (l'adresse du
/// projet et sa clé « anon »), mais elles appartiennent au distributeur de
/// l'application : elles sont donc fixées ici, une fois, et l'élève n'a jamais
/// à les coller. Il ne voit qu'un bouton « Se connecter avec Google ».
///
/// À remplir après avoir créé le projet (Supabase → Project Settings → API) et
/// activé le fournisseur Google (Authentication → Providers → Google) :
///   Url    : https://abcdefgh.supabase.co
///   AnonKey: la clé « anon public »
/// Il faut aussi autoriser les adresses de retour locales
/// (Authentication → URL Configuration → Redirect URLs). Jarvis bascule sur le
/// port suivant si le précédent est pris : les six lignes sont donc à ajouter,
/// avec ** pour couvrir l'état placé dans le chemin :
///   http://127.0.0.1:43117/callback/**
///   http://127.0.0.1:43118/callback/**
///   … jusqu'à 43122.
/// </summary>
public static class SupabaseProject
{
    public const string Url = "";

    public const string AnonKey = "";

    public static bool Configured => Url.Length > 0 && AnonKey.Length > 0;
}

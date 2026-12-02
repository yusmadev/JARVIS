using System.Net;

namespace Jarvis.Core;

/// <summary>
/// La page que le navigateur affiche à la fin d'une connexion OAuth, servie par
/// le petit serveur local de Jarvis. Elle est autonome — aucune police, aucun
/// script, aucune ressource distante — et suit le thème clair ou sombre du
/// navigateur. Deux tons : la réussite (coche, accent de l'application) et le
/// refus (croix, rouge).
/// </summary>
public static class OAuthPage
{
    public static string Render(string heading, string message, bool success)
    {
        string icon = success
            ? "<path d=\"M20 6 9 17l-5-5\" />"
            : "<path d=\"M18 6 6 18M6 6l12 12\" />";
        string tone = success ? "" : " refused";
        string title = WebUtility.HtmlEncode(heading);
        string body = WebUtility.HtmlEncode(message);
        return $$"""
<!doctype html>
<html lang="fr">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{{title}} — Jarvis</title>
<link rel="icon" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'%3E%3Ccircle cx='16' cy='16' r='14' fill='%233D5AF1'/%3E%3C/svg%3E">
<style>
  :root {
    color-scheme: light dark;
    --bg: #f4f5fb;
    --sheet: #ffffff;
    --ink: #1b2333;
    --muted: #66707f;
    --accent: #3d5af1;
    --accent-soft: rgba(61, 90, 241, .12);
    --danger: #c23b3b;
    --danger-soft: rgba(194, 59, 59, .12);
    --line: rgba(120, 130, 160, .16);
  }
  @media (prefers-color-scheme: dark) {
    :root {
      --bg: #101320;
      --sheet: #171b2a;
      --ink: #eef1f9;
      --muted: #9aa4ba;
      --accent: #8da2ff;
      --accent-soft: rgba(141, 162, 255, .16);
      --danger: #ff9a9a;
      --danger-soft: rgba(255, 154, 154, .14);
      --line: rgba(140, 152, 180, .18);
    }
  }
  * { box-sizing: border-box; }
  body {
    margin: 0;
    min-height: 100vh;
    display: grid;
    place-items: center;
    padding: 28px;
    background:
      radial-gradient(120% 120% at 50% -10%, var(--accent-soft), transparent 62%),
      var(--bg);
    color: var(--ink);
    font-family: "Segoe UI Variable Text", "Segoe UI", system-ui, -apple-system, sans-serif;
    -webkit-font-smoothing: antialiased;
  }
  main {
    width: min(100%, 440px);
    padding: 40px 34px 28px;
    border-radius: 22px;
    background: var(--sheet);
    text-align: center;
    box-shadow: 0 30px 70px -40px rgba(16, 20, 33, .55), 0 0 0 1px var(--line);
  }
  main.refused {
    background:
      radial-gradient(120% 120% at 50% 0%, var(--danger-soft), transparent 70%),
      var(--sheet);
  }
  .mark {
    width: 60px;
    height: 60px;
    margin: 0 auto 20px;
    display: grid;
    place-items: center;
    border-radius: 19px;
    color: var(--accent);
    background: var(--accent-soft);
  }
  .refused .mark { color: var(--danger); background: var(--danger-soft); }
  h1 {
    margin: 0 0 8px;
    font-size: 21px;
    font-weight: 600;
    letter-spacing: -.01em;
  }
  p {
    margin: 0;
    font-size: 15px;
    line-height: 1.6;
    color: var(--muted);
  }
  footer {
    margin-top: 26px;
    padding-top: 15px;
    border-top: 1px solid var(--line);
    font-size: 11px;
    letter-spacing: .16em;
    text-transform: uppercase;
    color: var(--muted);
    opacity: .7;
  }
  @media (prefers-reduced-motion: no-preference) {
    main { animation: rise .4s ease-out both; }
    .mark svg { animation: pop .35s ease-out .1s both; }
  }
  @keyframes rise { from { opacity: 0; transform: translateY(10px); } }
  @keyframes pop { from { opacity: 0; transform: scale(.8); } }
</style>
</head>
<body>
<main class="sheet{{tone}}">
  <div class="mark" aria-hidden="true">
    <svg width="28" height="28" viewBox="0 0 24 24" fill="none" stroke="currentColor"
         stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round">{{icon}}</svg>
  </div>
  <h1>{{title}}</h1>
  <p>{{body}}</p>
  <footer>Jarvis</footer>
</main>
</body>
</html>
""";
    }
}

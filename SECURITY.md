# Sécurité — PulseBeat

## Site web (protection XSS)

Le site dans `docs/` est statique et applique ces règles :

- **Politique CSP stricte** dans `index.html` : `default-src 'self'`, `script-src 'self'`,
  `style-src 'self'`, `object-src 'none'`, `base-uri 'self'`, `form-action 'self'`.
  Aucun script ou style en ligne, aucun code externe.
- **Aucun `innerHTML`** : le JavaScript (`site/assets/app.js`) écrit uniquement avec
  `textContent` et modifie les attributs avec `setAttribute`.
- **Liens vérifiés** : une URL lue depuis un attribut `data-url` n'est acceptée que si elle est en
  `https://`, sur l'hôte `github.com`, dans le dépôt `CypherDev121/pulsebeat`. Sinon, le lien de
  repli est utilisé.
- **Échappement HTML** : tout texte visible est écrit en dur dans le HTML (pas de contenu venu
  d'un utilisateur ou d'une URL).
- **`rel="noopener"`** sur tous les liens externes.
- **Référent limité** : `Referrer-Policy: strict-origin-when-cross-origin`.

## Application de bureau

- L'installateur extrait l'archive dans `%LOCALAPPDATA%\Programs\PulseBeat` uniquement.
  Chaque chemin extrait est vérifié pour bloquer le « zip slip » (sortie du dossier cible).
- L'installateur ne demande pas de droits administrateur (`asInvoker`).
- Le coeur Rust valide toutes les données de beatmap (UTF-8, nombres finis, 10 000 notes max,
  positions bornées entre 0 et 1). Une entrée invalide renvoie `-1`.
- L'API C vérifie les pointeurs nuls avant chaque accès.

## Signaler une vulnérabilité

Ouvre une « Security advisory » privée sur
<https://github.com/CypherDev121/pulsebeat/security/advisories/new>.
N'ouvre pas d'issue publique pour une vulnérabilité.

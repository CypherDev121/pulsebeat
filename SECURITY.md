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

## Avertissement SmartScreen (Windows)

Windows peut afficher « Windows a protégé votre ordinateur » avec « Éditeur inconnu » au
lancement de `PulseBeat-Setup.exe`. Ce n'est pas un virus : l'exécutable n'est pas signé
numériquement. Les versions publiées (v0.2.0 et avant) ne sont pas signées.

- Pour installer : cliquer sur « Informations complémentaires » puis « Exécuter quand même ».
- Pour vérifier le fichier : comparer son empreinte SHA-256 avec le fichier `SHA256SUMS.txt`
  joint à la release GitHub (`certutil -hashfile PulseBeat-Setup.exe SHA256`).
- Pour supprimer l'avertissement pour tous les utilisateurs : il faut un certificat de signature
de code (OV ou EV, acheté auprès d'une autorité reconnue, avec vérification d'identité).
  Un certificat auto-signé ou une licence ne suffit pas : Windows ne lui fait pas confiance.
- Le build signe automatiquement les exécutables si les variables `PB_SIGN_CERT` (chemin du
  fichier `.pfx`) et `PB_SIGN_PASS` (mot de passe) sont définies. Il utilise `signtool.exe`
  avec horodatage SHA-256. Le résultat se vérifie avec
  `Get-AuthenticodeSignature dist\PulseBeat-Setup.exe`.
- La licence MIT ne change rien à SmartScreen ni à UAC : elle donne seulement des droits sur le code.

## UAC (droits administrateur)

- L'installateur et le jeu demandent le niveau `asInvoker` : ils s'installent dans
  `%LOCALAPPDATA%` et n'ont pas besoin de droits administrateur.
- Pour exécuter en administrateur : clic droit sur `PulseBeat-Setup.exe` puis
  « Exécuter en tant qu'administrateur ». Windows demande l'accord UAC.
  Le programme ne demande pas l'élévation automatiquement.

## Signaler une vulnérabilité

Ouvre une « Security advisory » privée sur
<https://github.com/CypherDev121/pulsebeat/security/advisories/new>.
N'ouvre pas d'issue publique pour une vulnérabilité.

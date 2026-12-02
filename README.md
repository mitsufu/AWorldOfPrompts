# Tout est prompt — DevDay.be 2026

Exemples C# volontairement minimalistes pour observer ce que les frameworks IA
cachent : requêtes HTTP, contexte, tools et boucles d'orchestration.

## Démo 01 — Hello LLM

Cette première démo appelle directement l'API Responses d'OpenAI avec
`HttpClient`. Elle affiche la requête HTTP simplifiée, la réponse JSON brute,
puis le texte destiné à l'utilisateur.

Prérequis :

- .NET 10 SDK
- une clé et une facturation configurées sur la plateforme API OpenAI

Créez un fichier `.env` à la racine du dépôt (il est ignoré par Git) :

```dotenv
OPENAI_API_KEY=sk-...
# OPENAI_MODEL=gpt-4o-mini
```

La bibliothèque partagée `PromptDemos.Common` charge automatiquement ce
fichier au démarrage et centralise la plomberie HTTP/JSON commune aux démos.
Une variable déjà définie dans le terminal reste prioritaire.

Dans PowerShell :

```powershell
dotnet run --project .\src\01-HelloLlm
```

La clé est volontairement lue depuis l'environnement et masquée dans la trace.
Le modèle par défaut est `gpt-4o-mini`; la variable `OPENAI_MODEL` permet de le
changer sans modifier le code.

## Démo 02 — Mémoire conversationnelle

Cette deuxième démo conserve les messages de l'utilisateur et de l'assistant
dans une `List<Message>`. À chaque tour, tout l'historique est renvoyé à l'API :
la mémoire appartient donc au client, pas au modèle.

```powershell
dotnet run --project .\src\02-ConversationMemory
```

La commande `/reset` efface la mémoire et `/exit` termine la conversation. Le
programme affiche le JSON envoyé afin de rendre visible la croissance du
contexte au fil des échanges.

## Démo 03 — Sortie JSON structurée

Cette démo transforme une description libre d'une société en données typées.
Le client fournit un JSON Schema strict via `text.format` : le modèle doit
retourner le nom de la société et la liste de ses associés avec leur rôle et
leur participation. Le JSON obtenu est ensuite désérialisé en objets C#.

```powershell
dotnet run --project .\src\03-StructuredOutput
```

Le programme charge les statuts fictifs situés à la racine dans
`statuts-promptopolis.txt`. Ce même document est réutilisé par les démos
suivantes. La trace montre
successivement le schéma et le document envoyés, les champs `output` et `tools` de la réponse, puis
les objets parcourus par le code client. Un autre fichier peut être fourni en
argument :

```powershell
dotnet run --project .\src\03-StructuredOutput -- .\mes-statuts.txt
```

## Démo 04 — Tool calling et frontière CLIENT | LLM

Le modèle ne peut pas lire directement le registre local des associés. Le
client lui décrit un tool `rechercher_associe`; le modèle choisit ses arguments,
puis le code C# valide l'appel, lit le fichier local et renvoie le résultat au
modèle. Une seconde requête produit enfin la réponse destinée à l'utilisateur.

```powershell
dotnet run --project .\src\04-ToolCalling
```

Saisissez d'abord un bonjour, puis appuyez sur Entrée sur une ligne vide pour
poser la question par défaut « Quelle est la participation de Nova Ventures ? ».
Le modèle choisit quand
appeler le tool. La trace indique aussi les tours sans appel d'outil.
Chaque requête affiche l'historique complet dans `input`, avec les messages,
les appels d'outil et leurs résultats.
Utilisez `/reset` pour effacer le contexte et `/exit` pour quitter.

## Démo 05 — Où mettre le foreach ?

La démo repart des statuts et compare deux orchestrations, sélectionnées par le
booléen `deterministic` dans `Program.cs`.

- `false` enregistre `SendEmailToAssociate` : le LLM extrait les associés,
  décide lesquels ne sont pas dirigeants et appelle le tool séquentiellement
  pour chacun. La boucle et le `if` sont pilotés par le LLM.
- `true` enregistre `SendEmailToAssociates` : le LLM transmet une fois la liste
  complète et la méthode C# effectue le filtre et le `foreach`.

```powershell
dotnet run --project .\src\05-WhereIsTheForeach
```

L'envoi est simulé dans le terminal à partir du nom de l'associé : aucun e-mail
réel n'est envoyé.

## Démo 06 — RAG

Les statuts sont découpés par article puis vectorisés avec
`text-embedding-3-small`. La question est vectorisée à son tour et le client
calcule la similarité cosinus pour sélectionner les quatre extraits les plus
proches. Seuls ces extraits augmentent le prompt envoyé au modèle de génération.

```powershell
dotnet run --project .\src\06-Rag
```

La variable `OPENAI_EMBEDDING_MODEL` permet de changer le modèle d'embedding.
La trace expose les quatre phases : indexation, retrieval, augmentation et
génération.

## Démo 07 — MCP

Cette démo sépare un client et un serveur MCP local. Le client lance le serveur
en sous-processus et échange avec lui des messages JSON-RPC sur `stdin/stdout` :
il découvre d'abord les tools avec `tools/list`, puis appelle
`rechercher_statuts` avec `tools/call`. Le serveur cherche alors dans le fichier
de statuts partagé.

```powershell
dotnet run --project .\src\07-Mcp
```

La démo suit MCP `2026-07-28`, dont le cœur est sans session : chaque requête
transporte sa version de protocole et l'identité du client dans `_meta`. Aucun
LLM ni appel réseau n'est utilisé, afin de rendre visible le rôle exact de MCP.

## Démo 08 — Boucle agentique

Le modèle reçoit un objectif mais pas le document. Il dispose de trois tools
locaux : `lister_articles`, `lire_article` et `additionner_pourcentages`. Le
client répète ensuite une boucle générique : le LLM choisit une action, le C#
l'exécute, son résultat devient une observation, puis le LLM décide de l'étape
suivante ou produit la réponse finale.

```powershell
dotnet run --project .\src\08-AgentLoop
```

`previous_response_id` relie chaque tour au précédent. La limite de dix tours
évite qu'un agent qui ne converge pas boucle indéfiniment. La trace expose les
actions et observations, mais pas le raisonnement interne du modèle.

## Démo 09 — Orchestration multi-agents

Cette dernière démo confie la même mission à deux agents spécialisés et isolés.
L'agent juridique étudie la gouvernance pendant que l'agent financier contrôle
le capital et les participations. Les deux appels s'exécutent en parallèle avec
`Task.WhenAll`. Un troisième agent coordinateur reçoit ensuite uniquement leurs
rapports et produit la note finale.

```powershell
dotnet run --project .\src\09-MultiAgent
```

La trace matérialise la délégation, les handoffs et le coût cumulé en tokens.
Elle montre aussi une contrepartie du multi-agent : le document est envoyé aux
deux spécialistes, donc une meilleure spécialisation peut augmenter le coût.

## Progression envisagée

1. appel HTTP brut ;
2. conversation et mémoire (`List<Message>`) ;
3. sortie JSON structurée pour extraire des associés ;
4. tool calling et frontière `CLIENT | LLM` ;
5. « Où mettre le foreach ? » ;
6. RAG ;
7. MCP ;
8. boucle agentique ;
9. orchestration et multi-agents.

La suite naturelle consiste à remonter vers Semantic Kernel, Microsoft Agent
Framework ou un autre framework : non pour changer ces mécanismes, mais pour
encapsuler les boucles, tools, handoffs, traces et garde-fous désormais visibles.

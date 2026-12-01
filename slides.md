# Ai Engineering, a world of prompts.

DevDay.be 2026 · Neuf démos en C# et .NET

Du premier appel HTTP à l’orchestration multi-agents

---

## Vous utilisez déjà l’IA tous les jours

- Vous discutez avec elle. Elle cherche sur le Web, retrouve vos fichiers et résume vos réunions.
- Elle vous assiste dans vos tâches bureautiques, en marketing et en design.
- Sur vos projets de développement, elle peut écrire du code, lancer des tests et vous aider à corriger les problèmes.

**Comment passe-t-on d’un modèle qui génère du texte à une application qui agit ?**

---

## Du modèle aux workflows agentiques

- Côté utilisateur, des assistants comme Copilot intègrent l’IA aux outils du quotidien.
- Côté développement, LangChain, LangGraph, Semantic Kernel et Microsoft Agent Framework (MAF) aident à relier modèles, outils et workflows.
- Le modèle peut choisir la prochaine action. Le code déterministe fournit les outils, valide les appels et fixe les limites d’exécution.

---

## Derrière un chat web

Une seule demande peut déclencher une recherche sur le Web, la lecture de fichiers, de l’OCR et des calculs.

**« Compare ces trois devis PDF. »**

L’assistant récupère les devis, extrait le texte des pages scannées, ramène les montants à une base comparable et produit un tableau qui renvoie aux pages sources.

---

## Derrière un assistant de développement

Il peut consulter un dépôt, lire et écrire du code, des spécifications et des tests, refactorer une application, ou chercher des packages et des exemples sur le Web.

**« Corrige le bug signalé dans ce ticket. »**

L’assistant lit le ticket, repère le code concerné, écrit un test qui reproduit le bug, corrige le code, relance les tests et prépare une proposition de pull request.

---

## Après une réunion ou une campagne

- **Réunion** · L’assistant relève les décisions dans la transcription, retrouve le document évoqué et prépare les tâches à valider. Il signale les responsables ou les échéances qui restent à préciser.
- **Marketing** · L’assistant rapproche les résultats d’une campagne du brief, calcule les écarts et propose des variantes de message à partir des résultats observés.

---

## Qui décide de l’étape suivante ?

Vous posez une seule question. Derrière, l’application peut enchaîner plusieurs appels au modèle, des lectures de fichiers et des opérations exécutées par le code.

Dans les neuf démos, on va suivre ce partage des rôles dans le code C# et dans les traces du terminal.

---

## Un fil rouge, Promptopolis

Une société fictive, des statuts et un registre d’associés.

À partir de ces données, on va extraire des faits, retrouver les bons articles, puis demander à plusieurs spécialistes de produire une synthèse.

---

## 01 · Hello LLM

**Que contient un appel au modèle ?**

- Le client envoie le modèle et la consigne à l’API Responses avec `HttpClient`.
- L’API renvoie du JSON. Le client en extrait le texte à afficher.

**À montrer en direct** · La requête HTTP, le JSON brut et le texte final.

---

## 02 · Mémoire conversationnelle

**Comment le modèle se souvient-il de mon prénom ?**

- Le client conserve les messages dans une `List<Message>`.
- À chaque tour, il renvoie tout l’historique.

**À montrer en direct** · Donner son prénom, demander au modèle de le rappeler, puis refaire la demande après `/reset`.

---

## 03 · Sortie JSON structurée

**Comment passer des statuts à des objets C# ?**

`Statuts → réponse conforme au JSON Schema → objets C#`

- Le schéma strict fixe la forme de la réponse.
- Le client désérialise les associés, leurs rôles et leurs participations.

**À montrer en direct** · Suivre un associé depuis le texte source jusqu’à l’objet C#. Le schéma encadre la structure. L’exactitude des valeurs se vérifie dans les statuts.

---

## 04 · Tool calling

**Qui consulte le registre des associés ?**

1. Le modèle demande un appel à `rechercher_associe` pour Nova Ventures.
2. Le client valide les arguments et lit le registre local.
3. Le client transmet le résultat au modèle, qui formule la réponse.

**À montrer en direct** · Repérer dans la trace le moment où le C# prend la main.

---

## 05 · Où mettre le foreach ?

Même objectif dans les deux modes. Simuler un envoi aux associés non dirigeants.

| Mode | Décision et exécution |
| --- | --- |
| `deterministic = false` | Le modèle filtre les associés et demande un appel par destinataire. |
| `deterministic = true` | Le modèle fournit la liste en un appel. Le C# applique le filtre et parcourt les destinataires. |

**À montrer en direct** · Comparer les traces et compter les appels d’outil.

---

## 06 · RAG

**Quels articles donner au modèle pour répondre à la question ?**

1. Découper les statuts par article et vectoriser les extraits.
2. Vectoriser la question et classer les extraits par similarité cosinus.
3. Ajouter les quatre extraits les plus proches au prompt de génération.

**À montrer en direct** · Lire les articles sélectionnés avant de regarder la réponse.

---

## 07 · MCP

**Comment un client découvre-t-il et appelle-t-il un outil externe ?**

- Le client lance un serveur MCP local et échange du JSON-RPC sur `stdin/stdout`.
- `tools/list` découvre les outils. `tools/call` exécute `rechercher_statuts`.

**À montrer en direct** · Lire les deux échanges dans le terminal. Cette démo tourne localement et sans LLM.

---

## 08 · Boucle agentique

**Que se passe-t-il quand une seule action ne suffit pas ?**

`Le modèle choisit une action → le C# l’exécute → le modèle reçoit le résultat`

- L’agent peut lister les articles, en lire un et additionner des pourcentages.
- Le client répète la boucle jusqu’à la réponse finale, avec une limite de dix tours.

**À montrer en direct** · Suivre une décision prise à partir du résultat de l’action précédente.

---

## 09 · Orchestration multi-agents

**Comment répartir l’analyse des statuts ?**

- Deux spécialistes travaillent en parallèle. L’un analyse la gouvernance, l’autre le capital et les participations.
- Le coordinateur reçoit leurs deux rapports et produit la synthèse.

**À montrer en direct** · Comparer les rapports, la synthèse et le total de tokens. Le document est transmis aux deux spécialistes.

---

## Ce qu’on délègue, ce qu’on garde dans le code

- **Au modèle** · Comprendre le texte, extraire des faits et formuler une réponse.
- **Au code** · Valider les entrées, appliquer les règles métier, exécuter les actions et borner les boucles.
- **Au framework** · Encapsuler les appels, les outils, les transferts et les traces. C’est le prolongement avec Semantic Kernel ou Microsoft Agent Framework.

---

## Questions

Dans vos applications, quelles décisions laisseriez-vous au modèle et quelles règles écririez-vous en C# ?

[Dépôt et instructions pour rejouer les démos](https://github.com/mitsufu/AWorldOfPrompts)

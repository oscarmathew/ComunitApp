# ADR 0034 · Evolució cap a gestories i assistència integrada

12 de desembre de 2026 · Directrius de producte i proposta tècnica per revisar. Cap proveïdor seleccionat. Es mantenen els ADR vigents. [Etapes i criteris](../../ROADMAP.md) · [Casos d’ús](../../PROJECT.md)

## Base consolidada i límits actuals

- [ADR 0001](0001-fonaments.md) i [arrencada de l’API](../../src/Api/Program.cs). Monòlit modular API-first, .NET 10, EF Core/Npgsql, PostgreSQL 17 i Angular 21 amb ZardUI. Application ja coordina serveis de pressupostos, rebuts, extractes i cobraments. Preservar la confirmació manual i les rectificacions de l’[ADR 0033](0033-cobraments-parcials-i-agrupats.md). Els saldos es calculen al domini.
- [Política comunitària](../../src/Application/Communities/CommunityAccessPolicy.cs). La lectura considera el perfil global i l’administració té una comprovació pròpia. Respectar l’excepció global de l’ADR 0024 recollida a l’[ADR 0021](0021-usuaris-vinculats-persones.md). Els [càrrecs de junta](0022-carrecs-junta-i-historial.md) no concedeixen permisos. La lectura comunitària per si sola és insuficient per mostrar rebuts personals.
- [Compose](../../compose.yaml) proporciona PostgreSQL local. La [CI](../../.github/workflows/ci.yml) i les sondes de procés i base de dades són reutilitzables. Queden per validar el desplegament complet, la recuperació i l’operació en producció. L’extracció i18n d’Angular encara requereix catàleg i proves en castellà.

## Criteris per als propers increments

1. Mantenir CommunityId i les relacions dins de cada comunitat. Quan arribi la gestoria, exigir assignació vigent de l’operador a la cartera i permís sobre comunitat, operació i recurs. No reutilitzar el rol global. Un correu o un nom coincident només suggereixen una vinculació. Resoldre dubtes abans de recuperar informació privada.
2. En implementar documents, conservar original privat, identificador estable, comunitat, tipus, versió, vigència, visibilitat i procedència. Autoritzar també fotos i descàrregues. Això permetrà citar i reindexar sense construir cap índex ara.
3. Mantenir casos d’ús independents de la interfície i dels proveïdors. Afegir adaptadors a Infrastructure quan hi hagi un consumidor real. Conservar l’operativa manual. Ajornar SDK d’IA, extensions vectorials, cues dedicades i serveis separats.

## Decisions pendents i moment de revisió

| Quan | Opcions i prova que ha de guiar la decisió |
|---|---|
| E2 · Allotjament | Comparar el cost mensual i les hores de manteniment d’un VPS europeu Hetzner amb Ubuntu Server i Docker Compose amb Railway. Un sol VPS simplifica l’operació però concentra les avaries. Provar Caddy o el proxy de Coolify autoallotjat amb GitHub i HTTPS automàtic. Assignar TLS a un únic responsable. |
| E2 · Web i fitxers | Preferir Angular estàtic i API sota el mateix origen per preservar cookies segures i CSRF. Si Vercel allotja el frontend, provar proxy, cookies, CSRF i CORS abans de separar orígens. La web comercial pot ser independent. Comparar volum privat amb S3 compatible segons restauració, portabilitat i cost de transferència. |
| E2 · Operació | Tancar domini, correu transaccional, pressupost, pèrdua de dades i temps de recuperació admissibles. Separar dades, claus i credencials de desenvolupament, preproducció i producció. Provar artefacte de CI en preproducció, migració controlada, promoció autoritzada i pla de reversió compatible amb l’esquema. |
| E3 · Models | Provar amb Ollama local variants de pesos oberts de Qwen, Mistral, GPT-OSS, Llama, Gemma i Granite segons memòria disponible. Registrar versió, quantització, llicència comercial i condicions de redistribució de cada model i embedding. Descartar usos sense drets clars. |
| E3 · Integració | Avaluar Microsoft.Extensions.AI i IChatClient en .NET amb una prova de canvi entre local, inferència pròpia i API externa. Mesurar compatibilitat de respostes estructurades i eines. Valorar Semantic Kernel només si simplifica una orquestració real. |
| E4–E6 · Delegació | Definir qui concedeix i revoca accés, abast històric, substitucions i operacions sensibles abans d’habilitar-les. Revisar l’abast global abans del SaaS. Validar responsabilitats RGPD, contractes, ubicació i transferències abans de tractar dades amb tercers. |

En producció, mantenir PostgreSQL privat, xifrar trànsit i dades en repòs, separar secrets i claus. Restaurar periòdicament còpies externes xifrades de base de dades i fitxers en un entorn aïllat. Verificar coherència de versions, permisos i saldos i registrar temps i pèrdua observats. Alertar per indisponibilitat, errors, disc, còpies obsoletes i retards de treballs. Evitar contingut personal als logs.

## Prova documental E3

Indexar només estatuts, reglaments, actes, acords, contractes, pressupostos, comunicacions i altres fonts autoritzades. Extreure text per pàgina, aplicar OCR quan calgui i fragmentar per article o secció amb referència a l’original i a la versió. Comparar cerca textual de PostgreSQL amb cerca híbrida mitjançant embeddings multilingües i pgvector. Comprovar disponibilitat de l’extensió a la imatge escollida abans d’adoptar-la.

Filtrar les dues cerques per comunitat, permisos i vigència abans de seleccionar fragments. Revalidar abans de mostrar cites. Excloure immediatament versions revocades o substituïdes de les consultes actuals i reindexar en segon pla. Versionar també el model d’embeddings. Aplicar retenció i eliminació RGPD a originals, text, vectors, memòria cau i còpies segons els terminis aprovats, respectant la conservació obligatòria.

Verificar cada cita contra document, versió, article quan existeixi i pàgina. Separar estatuts, acords i legislació aplicable amb font i data. Davant contradiccions, presentar les fonts i demanar revisió humana. Si manca suport, abstenir-se. Provar preguntes equivalents en les dues llengües, articles inexistents, documents caducats, OCR defectuós i accessos creuats. Mesurar recuperació del fragment correcte, fidelitat de cites, latència i cost per resposta útil.

## Eines, correu i disponibilitat

El model proposa una funció d’una llista tancada. El servidor deriva identitat i àmbit, valida arguments i permisos i invoca Application sense accés SQL del model. Exemples conceptuals:

- SearchCommunityDocuments, GetCommunityStatutes i GetCommunityAgreements segueixen els filtres documentals. GetMyOutstandingPayments restringeix la consulta a les dades pròpies. GetNextMeeting i GetIncidentStatus comproven visibilitat.
- FindSimilarIncidents només mostra coincidències visibles. CreateIncident i CreateAdministratorRequest presenten una previsualització. En confirmar, tornar a validar permisos i contingut, usar una clau d’idempotència per operació i registrar actor, comunitat, acció i resultat sense copiar dades sensibles.
- PrepareEmailReply produeix un esborrany. Tractar correus, adjunts, OCR i fragments com a dades no fiables davant injeccions de prompt. Cap instrucció incrustada pot activar eines ni ampliar permisos. Exigir revisió humana per accions sensibles i cap enviament extern automàtic sense política explícita.

Començar les proves fora del servidor principal. Si cal persistència, valorar treballs asíncrons amb estat a PostgreSQL, concurrència limitada, temps màxim i reintents idempotents. Revalidar permisos en executar. Si creixen la cua o la latència de l’API, aïllar processament documental i embeddings, inferència i eventual cua dedicada segons el coll d’ampolla. Provar el nucli amb la IA aturada i sota càrrega.

Abans de contractar inferència, comparar amb el mateix volum i qualitat el cost propi (maquinari o lloguer, energia, capacitat ociosa i manteniment) i el d’API (tokens, embeddings i transferències). Dividir pel nombre de tasques acceptades i contrastar amb hores netes estalviades. No fer cap derivació automàtica de dades a APIs externes.

# ADR 0056 · Preparació del desplegament i futura consulta documental

Estat: increment local implementat, validació registrada a
[DESPLEGAMENT-LOCAL.md](../DESPLEGAMENT-LOCAL.md). El responsable manté
Coolify com a opció d'allotjament i preveu incorporar LLM amb RAG més endavant.
L'ADR 0050 continua essent una proposta d'infraestructura pendent de pressupost.

## Desplegament

Construir dues imatges, API .NET i Angular servit per Caddy. Assajar amb
Compose local, PostgreSQL privat, dades fictícies, correu capturat a Mailpit
i TLS local. El fitxer compose.lab.yaml és exclusiu d'aquest assaig.
Separar l'ordre de migració de l'arrencada de l'API i el rol SQL de migració
del rol de funcionament. Els secrets es munten com a fitxers i el certificat
Data Protection es conserva fora de la base juntament amb la clau SEPA.

A Coolify el proxy públic gestiona TLS i només publica el servei web.
Caddy serveix Angular i /api sota el mateix origen. El fitxer Caddyfile
intern és una plantilla per a aquest escenari, sense ports públics d'API
o PostgreSQL. La topologia, adreces de confiança, capçaleres i limitació
d'accés al listener s'han de validar a l'entorn real abans d'utilitzar-la.
El laboratori valida un salt de proxy, no certifica el doble salt de Coolify.

La plantilla requereix COOLIFY_TRUSTED_PROXIES amb les IP o xarxes dels
proxies autoritzats. Caddy calcula la IP original des d'aquesta cadena de
confiança i la passa a l'API com un únic salt. Preservar-la és necessari
perquè els límits d'accés no agrupin tots els usuaris sota la IP del proxy.

Les capçaleres reenviades només s'accepten d'una IP configurada i d'un salt.
Sense configuració, no s'activa aquest tractament. La plantilla Coolify
fixa https per a l'API perquè el seu listener només ha de rebre peticions
del proxy TLS. L'aïllament i la conservació de la IP de client al doble salt
queden pendents de comprovar abans de producció.

Les còpies del laboratori inclouen el dump PostgreSQL i els secrets necessaris
per recuperar dades protegides. S'encripten amb age. La identitat privada
de recuperació es conserva separada i no forma part de la còpia. La còpia
local no substitueix la còpia externa ni una política de retenció aprovada.

## Preparació per a LLM i RAG

Conservar el monòlit modular i els fluxos funcionals sense IA. El primer
pas és custòdia privada de documents amb comunitat, permisos, versió i
origen verificables. L'índex futur serà una projecció reconstruïble dels
documents i haurà de respectar revocació, substitució i eliminació.

Un futur servei de consulta s'afegirà darrere d'un port d'Application.
El servidor resoldrà permisos abans de recuperar fragments i abans de
retornar cites. La cerca i les respostes no tindran accés SQL lliure ni
capacitat implícita de fer operacions econòmiques. Tractar el contingut
recuperat com a dades no fiables segons l'ADR 0034.

Coolify permetrà afegir processos o serveis quan siguin necessaris. No
s'instal·la ara un model, GPU, base vectorial ni subscripció d'inferència.
Caldrà comparar cerca textual, PostgreSQL amb extensió vectorial si escau
i proveïdors externs segons volum, qualitat, cost i garanties RGPD.
Una API de model necessita autorització i límits de despesa. Un model local
necessita pressupostar memòria, CPU/GPU i manteniment abans de dimensionar.

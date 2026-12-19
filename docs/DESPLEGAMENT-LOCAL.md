# Assaig local del desplegament

## Abast

Laboratori amb dades fictícies, TLS local, API en Staging i correu capturat
a Mailpit. No publica serveis a Internet. Requereix Linux/WSL, Bash,
OpenSSL, Docker amb BuildKit i Compose. No utilitzar aquest Compose per
desplegar dades reals. El pas a Coolify és a l'ADR 0056.

Executar des de l'arrel del repositori. No publicar la sortida de
`docker compose config` amb secrets d'altres entorns. `config --quiet`
permet validar-ne la sintaxi sense mostrar la configuració.

## Construcció i arrencada

```bash
bash deploy/prepare-lab.sh
dc() { docker compose -p comunitapp-lab -f deploy/compose.lab.yaml "$@"; }
dc config --quiet
dc build api web backup
dc up -d --wait postgres mailpit
dc run --rm migrate
dc run --rm permissions
dc up -d --wait api web
```

`prepare-lab.sh` crea claus noves i es nega a sobreescriure un directori
existent. Conserva `deploy/local/` per a la mateixa base de dades.
Els fitxers són llegibles pels usuaris dels contenidors; el directori
host és privat (0700) i queda exclòs de Git i del context de construcció.
La contrasenya del certificat i la clau SEPA es carreguen com a secrets
de fitxer. El certificat es munta separadament.

El laboratori utilitza 172.29.114.0/24. Si se solapa amb una xarxa existent,
configurar conjuntament `LAB_SUBNET` i `LAB_PROXY_IP`, una IP lliure de la
mateixa xarxa per al servei web. `LAB_HTTPS_PORT` canvia el port local
publicat. El servei API només accepta capçaleres reenviades d'aquesta IP.

Per a hosts amb poc espai de construcció, es pot publicar l'API amb l'SDK
local i construir només el runtime. Aquest resultat funciona amb el mateix
Compose; no executar després un `dc build api` que el substitueixi.

```bash
dotnet publish src/Api/Api.csproj -c Release -o deploy/local/publish /p:UseAppHost=false
docker build -f deploy/api.runtime.Dockerfile -t comunitapp-api:lab deploy/local/publish
dc build web backup
```

Si una xarxa de desenvolupament requereix una CA de proxy, aplicar les
instruccions de l'entorn i muntar-la com a secret BuildKit només als passos
que ho necessitin. No desactivar la verificació TLS ni incorporar la CA de
l'entorn al repositori o a les imatges finals.

El workflow manual `Container build (manual)` permet verificar una imatge
des de fonts a GitHub Actions. No s'executa amb cada push, no publica
imatges i no desplega serveis. Consumirà minuts d'Actions quan s'activi;
comprovar la disponibilitat del pla abans d'utilitzar-lo. La CI habitual
manté les proves de backend/frontend i incorpora les proves del lector
de còpies.

## Comprovacions

Extreure el certificat públic de la CA local per comprovar el portal.
No confiar globalment en aquesta CA ni utilitzar-la en producció.

```bash
docker cp "$(dc ps -q web):/data/caddy/pki/authorities/local/root.crt" deploy/local/lab-ca.crt
curl --cacert deploy/local/lab-ca.crt https://localhost:8443/health/ready
curl --cacert deploy/local/lab-ca.crt https://localhost:8443/api/session/csrf
dc exec -T postgres sh < deploy/postgres/check-runtime-role.sh
python3 deploy/check-lab.py
```

Adaptar la URL si s'ha canviat `LAB_HTTPS_PORT`. Verificar també la pantalla
d'accés, l'absència d'OpenAPI fora de Development i que una ruta API inexistent
retorna un error API, sense servir index.html. El token CSRF i les cookies
són dades privades; no incorporar-ne la sortida a incidències o documents.

L'API normal no aplica migracions. `migrate` les aplica amb el propietari de
l'esquema i acaba sense escoltar HTTP. `permissions` concedeix DML al rol
d'aplicació, sense propietat, TRUNCATE ni escriptura de l'historial EF.
`/health/ready` exigeix connexió i absència de migracions pendents. Una
base buida retorna 503 sense que la comprovació hi apliqui migracions.
Executar ambdós passos després de cada nova migració. No és una política
de migracions sense interrupció: aturar escriptures i revisar compatibilitat
i còpia abans d'una actualització real.

L'alta inicial de l'administrador reutilitza `--setup-administrator` i les
variables `Setup__*` documentades al README. Utilitzar un compte fictici
nou i secret local. Staging manté MFA obligatori per a globals. No s'inclou
cap compte ni contrasenya per defecte a la imatge.

## Còpia xifrada

La imatge d'operacions utilitza age i clients PostgreSQL 17. Crear una
identitat de còpia només per al laboratori. No sobreescriure'n una existent.
Els UID/GID han de coincidir amb l'usuari host que posseeix el directori.

```bash
export LAB_UID="$(id -u)" LAB_GID="$(id -g)"
mkdir -m 700 deploy/local/backups
docker run --rm --user "$LAB_UID:$LAB_GID" \
  -v "$PWD/deploy/local:/state" comunitapp-operations:lab -c \
  'umask 077; age-keygen -o /state/backup-identity; age-keygen -y /state/backup-identity > /state/backup-recipient'
dc run --rm backup
```

El paquet xifrat conté dump, certificat Data Protection, clau SEPA i
credencials del laboratori. La identitat privada `backup-identity` queda
fora del paquet i dels muntatges del servei de còpia i s'ha de conservar
separadament. El servei rep només el destinatari públic. La pèrdua d'aquesta
identitat impedeix desxifrar-lo. El laboratori té un límit de restauració
de 512 MiB de contingut descomprimit.
Conservar els secrets sense canvis mentre es genera la còpia; una rotació
simultània podria separar la base i les claus que la protegeixen.

## Restauració en un projecte nou

Escollir una còpia i crear un directori buit privat. Els noms següents són
exemples: substituir `COPIA.tar.age` pel fitxer xifrat creat abans.

```bash
mkdir -m 700 deploy/local/restored
docker run --rm --user "$LAB_UID:$LAB_GID" --read-only --network none \
  --tmpfs /tmp:size=768m,mode=1777 \
  -v "$PWD/deploy/local/backup-identity:/identity/key:ro" \
  -v "$PWD/deploy/local/backups/COPIA.tar.age:/archive/backup.age:ro" \
  -v "$PWD/deploy/local/restored:/restore" \
  comunitapp-operations:lab /tasks/decrypt-backup.sh

export LAB_STATE_DIR=./local/restored
export LAB_SUBNET=172.29.115.0/24 LAB_PROXY_IP=172.29.115.10 LAB_HTTPS_PORT=8444
dr() { docker compose -p comunitapp-restored -f deploy/compose.lab.yaml "$@"; }
dr up -d --wait postgres
dr run --rm restore
dr run --rm permissions
dr exec -T postgres sh < deploy/postgres/check-runtime-role.sh
dr up -d --wait api web mailpit
```

La restauració es nega a treballar sobre una base que ja té taules a
public. El lector només admet els fitxers coneguts i rebutja enllaços,
duplicats, rutes externes i paquets incomplets. Si l'extracció falla,
descartar el directori parcial i revisar la causa abans de tornar a provar.
No executar `migrate` abans de restaurar, perquè crearia les taules.

Validar salut, accés, historials i dades protegides després de restaurar.
Les sessions antigues poden continuar sent vàlides perquè s'han recuperat
les claus: aquest comportament s'ha de preveure en el procediment real.
Per reprendre les còpies en el nou entorn, restablir el destinatari públic
de la identitat conservada (`age-keygen -y`) i el directori de sortida.
La identitat privada es munta només en el procés aïllat de desxifrat.

## Aturada i límits

`bash deploy/clean-lab.sh` atura i elimina només els contenidors dels dos
projectes de laboratori, conservant els volums, les còpies i les claus.
Les opcions següents permeten recuperar més espai de manera expressa.

```bash
bash deploy/clean-lab.sh --host-cache --images --build-cache
```

`--host-cache` elimina node_modules, .angular i dist del frontend; caldrà
fer `npm ci` i tornar a construir-lo quan es reprengui la UI. `--images`
retira les tres etiquetes d'imatges del laboratori. `--build-cache` elimina
la memòria cau de construcció de tot el motor Docker i pot obligar a
reconstruir altres projectes del mateix motor. Cap opció elimina volums.
Si Docker no respon, només es pot fer la neteja host i el procés acaba
amb codi 2. Cal recuperar el servei gestionat abans de retirar els
contenidors i les imatges; no esborreu manualment el seu magatzem intern.

`dc down` i `dr down` aturen els serveis conservant volums. Les variables
`LAB_*` continuen exportades: abans de reprendre el projecte original,
fer `unset LAB_STATE_DIR LAB_SUBNET LAB_PROXY_IP LAB_HTTPS_PORT`.
No utilitzar `down -v` llevat que es vulgui destruir expressament la base
fictícia corresponent.

La còpia externa, retenció, monitoratge operatiu, lliurament de correus,
configuració real de Coolify i revisió RGPD continuen pendents. Aquest
assaig no acredita que el producte estigui preparat per a dades reals.

En un host petit amb el driver Docker vfs pot faltar espai per executar
els dos entorns simultàniament. Es pot fer `dc down` conservant els volums
abans d'arrencar la restauració. El laboratori original es pot reprendre
amb els seus secrets i volums. La construcció de les imatges també pot
necessitar més disc que el seu funcionament.

## Registre de verificació

Verificat amb dades fictícies el 18 de desembre de 2026.

- 10 proves .NET de secrets de fitxer i reenviament de capçaleres superades,
  incloent-hi emissor no autoritzat, IP mapejada IPv6, host falsificat,
  directori absent i adreces invàlides.
- Passada final de 21 proves .NET, sense omissions, afegint dues proves
  de readiness amb PostgreSQL real i repetint les d'arrencada de migracions
  i protecció de sessions. La primera passada d'integració no tenia accés
  al PostgreSQL de la xarxa privada. S'ha habilitat una connexió de prova
  només a localhost i les 21 proves han passat en repetir-les.
- 6 proves Python del lector d'arxius superades, incloent-hi rutes externes,
  enllaços, duplicats, paquets incomplets i mida excessiva.
- Publicació Release de l'API i imatge runtime Alpine amb ICU i zones
  horàries. La construcció amb l'SDK dins Docker va esgotar el disc de
  l'entorn Cloud de 8 GB amb vfs; s'ha utilitzat la ruta documentada de
  publicació local. La construcció completa de l'API des de fonts dins
  Docker queda per verificar en un constructor amb prou espai.
- Build de producció d'Angular dins Docker i imatge web amb permisos de
  lectura per a l'usuari sense root. S'ha retirat la capability de bind
  de Caddy perquè el servei funciona en ports alts amb cap_drop ALL.
- Migració completa des d'una base buida amb rol migrador. L'API ha
  arrencat amb rol restringit, certificat i clau SEPA muntats. Les proves
  de SQL han denegat CREATE, TRUNCATE, desactivació de triggers, escriptura
  de l'historial EF i canvi de session_replication_role.
- TLS local verificat amb la seva CA, CSRF, sessió i MFA real de prova.
  Alta d'una comunitat, compte i perfil SEPA ficticis. API inexistent i
  OpenAPI retornen 404. check-lab.py ha passat a l'entorn restaurat.
- Recuperació de contrasenya amb missatge capturat al Mailpit intern,
  enllaç HTTPS amb el port de l'entorn restaurat i canvi correcte de
  contrasenya. El nou inici de sessió continua exigint MFA. Cap correu
  enviat a un servei extern.
- Chromium a 1440 i 390 px, amb pantalla d'accés renderitzada, sense
  errors JavaScript ni desbordament horitzontal. Captures revisades.
- Còpia xifrada amb age i restauració completa en un projecte nou.
  S'han comparat migracions, perfil protegit, claus Data Protection i
  recomptes. La cookie anterior continua sent reconeguda i el reintent
  del perfil SEPA verifica l'IBAN xifrat amb la clau recuperada, sense
  generar una nova versió. Repetir restore sobre la base poblada es rebutja.
- La plantilla Caddy per a Coolify ha superat la validació sintàctica amb
  un proxy de prova configurat. El desplegament real i el doble salt de
  proxy continuen pendents de verificació.

El proxy de xarxa injectat per l'entorn Cloud interceptava les peticions
de Caddy a l'API. El servei web del laboratori el desactiva explícitament
per mantenir aquest trànsit a la xarxa privada. S'han corregit també els
permisos d'scripts muntats i els secrets sense salt de línia final.
Les comprovacions s'han repetit després d'aquestes correccions.

Després de la millora de readiness, s'han compilat els projectes en Release,
verificat les 21 proves i construït la imatge runtime amb els assemblies
actualitzats. La darrera repetició del conjunt ha esgotat el disc abans de
crear el contenidor web. En reprendre l'entorn Cloud, el socket gestionat
de Docker no està disponible. La validació completa anterior de TLS,
MFA, còpia i restauració continua registrada; cal repetir el conjunt final
en un entorn amb prou espai i Docker operatiu. No s'han eliminat els volums
de dades ni les còpies fictícies per resoldre aquesta limitació.

En la neteja posterior s'han retirat únicament les dependències i els
fitxers generats del frontend. L'espai disponible ha passat de 176 a
538 MiB. S'han conservat el codi, SDK .NET, claus, còpies i volums. Docker
continua sense socket; la retirada dels seus artefactes resta pendent de
la recuperació del servei gestionat. clean-lab.sh s'ha validat amb Bash
i s'ha executat la branca host amb sortida 2 en absència de Docker. La
branca de neteja de contenidors i imatges queda pendent de comprovació real.

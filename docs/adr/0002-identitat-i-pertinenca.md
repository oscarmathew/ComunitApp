# ADR 0002 · Identitat i pertinences

ASP.NET Core Identity gestiona els comptes i les sessions web. Les cookies de sessió
són Secure, HttpOnly i SameSite Lax. L'inici i el tancament de sessió requereixen
un token antifalsificació. L'inici de sessió exigeix correu confirmat i combina
el bloqueig per compte d'Identity amb un límit de deu peticions per minut i IP.

Una pertinença enllaça un compte amb una comunitat mitjançant una clau composta
i dues claus foranes. El servidor obté l'identificador del compte de la sessió
i consulta les pertinences de la base de dades cada vegada que llista les comunitats.
La llista retorna DTOs amb el nom i la zona horària. El selector provisional continua
desant la seva preferència al navegador fins que es connecti a l'API.

El rol tècnic global `GlobalAdministrator` permet consultar la llista de totes
les comunitats. L'administració local es desa a cada pertinença i permet emetre
invitacions per a aquella comunitat. Els comptes poden acumular pertinences i
els dos nivells d'administració són independents. Una invitació ordinària
crea una pertinença de membre.

L'alta és només per invitació. L'API genera un token d'un sol ús amb 72 hores
de vigència i en desa el resum criptogràfic. L'acceptació i l'alta de la
pertinença es fan dins d'una transacció. Els comptes existents han d'iniciar
sessió amb el correu convidat. Per als comptes nous, el token verifica la
possessió de la invitació, que el procés de lliurament ha d'enviar directament
al correu de la persona convidada. El lliurament i l'aprovisionament dels
primers administradors encara estan pendents.

L'alta inicial es fa amb una ordre local de l'operador sobre una base de dades
sense usuaris. Requereix declarar explícitament la verificació externa de la
titularitat del correu. La creació del compte i l'assignació global comparteixen
transacció i bloqueig PostgreSQL. La resta d'altes continua pel flux d'invitacions.

El 4 de desembre de 2026 l'usuari confirma que els administradors globals
poden crear comunitats i els administradors locals poden editar les dades
generals de les seves comunitats. L'API exposa POST /api/communities i
PUT /api/communities/{communityId}, amb CSRF i validació del nom i la zona
horària. L'edició comprova la pertinença administrativa dins de la consulta
d'actualització. La creació no assigna automàticament administració local.

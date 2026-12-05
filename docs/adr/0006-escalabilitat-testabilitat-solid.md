# ADR 0006 · Escalabilitat, testabilitat i evolució SOLID

Data del 5 de desembre de 2026.

Estat de la decisió acceptat. Implementació de les garanties aplicables al codi actual
completada i verificada localment el 5 de desembre de 2026.
La [matriu de conformitat](../architecture/adr-0006-conformitat.md) identifica
les evidències i les condicions aplicables a funcionalitats i desplegaments futurs.
Aquest ADR complementa els ADR 0004 i 0005.

## Context

ComunitAPP és un monòlit modular amb Domain, Application, Infrastructure i Api.
Els casos d'ús depenen de ports definits a Application. Infrastructure implementa
persistència i Identity. Els controladors comparteixen adaptació HTTP i CSRF.
Hi ha proves unitàries de casos d'ús i proves HTTP amb PostgreSQL real.

El domini encara té entitats amb propietats modificables directament. La validació
d'entrades està repartida entre casos d'ús. Falten control de concurrència per
edicions, paginació de llistes i configuració operativa per executar diverses
instàncies. Les proves d'arquitectura actuals cobreixen una part de les dependències.

L'objectiu és desenvolupar titularitats i economia sobre una base que mantingui
invariants, permisos i consistència davant d'errors, concurrència i creixement.

## Decisions

### Casos d'ús amb responsabilitat delimitada

Application s'organitzarà per funcionalitat i, quan un servei acumuli responsabilitats
independents, per casos d'ús com CreateCommunity, UpdateProperty i AcceptInvitation.
Cada cas tindrà entrada explícita, resultat i dependències identificables.

Els controladors coordinaran binding, protecció HTTP i conversió de resultats.
La validació de negoci i les decisions d'autorització pertanyeran al cas d'ús.
Els ports descriuran capacitats concretes de persistència o integracions.

Les implementacions es registraran amb injecció de dependències. S'introduiran
abstraccions quan hi hagi un límit extern o una responsabilitat que calgui substituir
en proves. La necessitat de handlers, mediadors o pipelines s'avaluarà segons
la complexitat real dels casos d'ús.

### Invariants encapsulades al domini

Les entitats evolucionaran cap a construcció i modificació controlades mitjançant
constructors, factories o mètodes que preservin invariants. Les propietats que
condicionen regles de negoci tindran mutació restringida.

Els conceptes amb regles pròpies es representaran amb tipus explícits, incloent
tipus de finca, períodes de vigència, imports i coeficients. Els value objects
agruparan validació i igualtat quan el concepte ho requereixi.

Imports i coeficients utilitzaran decimal amb precisió definida. Dates civils
i instants UTC conservaran representacions diferenciades. La política financera
i d'arrodoniment es concretarà amb la comunitat abans d'implementar els càlculs.

El repartiment es modelarà amb regles configurables amb vigència i participants
elegibles. L'usuari ha confirmat repartiments per coeficient o a parts iguals.
Aquest ADR estableix l'estructura per representar-los. Les regles concretes
s'acordaran dins de la fase econòmica.

### Validació coherent i errors estables

FluentValidation validarà les entrades a Application. Domain protegirà les
invariants en qualsevol camí de construcció o modificació. Els validators
d'entrada i els mètodes del domini compartiran tipus i regles quan sigui necessari
per conservar un comportament coherent.

Els errors d'aplicació tindran codis estables i camps associats quan pertoqui.
Api els convertirà a ProblemDetails. Angular podrà associar aquests codis amb
textos traduïbles. La migració conservarà els contractes existents o introduirà
una transició explícita si el format requereix canvis.

### Concurrència i transaccions explícites

Les edicions susceptibles de sobreescriptura incorporaran control de concurrència
optimista. El client presentarà la versió llegida i l'escriptura comprovarà aquesta
versió atòmicament. Els conflictes retornaran un resultat específic i una resposta
HTTP documentada.

L'elecció concreta entre una propietat de versió i mecanismes propis de PostgreSQL
es decidirà a l'implementar el primer flux. Caldrà comprovar també la compatibilitat
amb les actualitzacions ExecuteUpdate existents.

Cada operació definirà el seu límit transaccional. L'acceptació d'invitacions
conservarà l'alta del compte, el consum del token i la pertinença dins de la mateixa
transacció. Les comprovacions d'ús únic es mantindran atòmiques.

L'alta inicial conservarà la serialització d'execucions concurrents. Les futures
operacions econòmiques i els processos reintentables definiran claus d'idempotència
i criteris de recuperació segons el seu cas d'ús.

### Aïllament i autorització per comunitat

Les dades pròpies d'una comunitat inclouran CommunityId. Les relacions entre
aquestes dades utilitzaran claus que impedeixin referències creuades.
El servidor derivarà la identitat de la sessió i comprovarà les pertinences.

Els criteris compartits d'accés s'agruparan en polítiques o serveis amb operacions
explícites. Cada cas d'ús declararà el permís necessari. Les escriptures conservaran
les comprovacions d'accés dins de l'operació atòmica quan la correcció ho requereixi.

Les proves cobriran lectures, escriptures i accessos directes per ID entre dues
comunitats. Documents, exportacions i tasques en segon pla incorporaran aquestes
mateixes garanties quan s'implementin.

### Consultes preparades per créixer

Les llistes incorporaran paginació amb mida limitada, filtres validats i ordenació
determinista. La selecció entre cursor i desplaçament dependrà del volum i de
l'estabilitat requerida. El contracte HTTP de cada llista descriurà la navegació.

Els repositoris projectaran només els camps necessaris i mantindran les consultes
executables a PostgreSQL. Els índexs s'ajustaran als filtres de tenant i als patrons
de consulta verificats. Les millores de rendiment es basaran en mesures.

### Verificació automàtica de l'arquitectura

Les proves d'arquitectura ampliaran la cobertura de referències entre assemblatges,
tipus i dependències de constructors. Domain mantindrà independència dels
frameworks d'infraestructura. Application dependrà de Domain i dels components
de validació aprovats. Infrastructure implementarà els ports i Api actuarà com
a adaptador i punt de composició.

Les proves unitàries cobriran invariants, permisos, validació i decisions dels
casos d'ús amb dependències substituïbles i temps controlable.
Les proves de contracte dels repositoris s'executaran amb PostgreSQL real per
verificar filtres, restriccions, transaccions, concurrència i conflictes.

La CI executarà aquestes comprovacions. La cobertura s'ampliarà amb cada nova
regla o límit de dependències que s'introdueixi.

### Classes base petites i composició

BaseController compartirà comportament HTTP. BaseLogic conservarà només les
capacitats comunes que necessitin els serveis derivats. BaseRepository compartirà
mecanismes d'EF Core amb accés protegit.

Les regles específiques es mantindran als casos d'ús i als repositoris concrets.
La composició permetrà afegir comportaments independents sense incrementar la
profunditat de la jerarquia. Les classes derivades conservaran els contractes
i les expectatives de les bases.

### Execució de diverses instàncies

El monòlit modular continuarà com a unitat de desplegament. Abans d'executar
diverses instàncies de l'API, es configuraran claus compartides i persistents
de Data Protection amb protecció i rotació adequades, perquè les cookies
puguin validar-se entre instàncies i després de reinicis.

Les tasques en segon pla requeriran coordinació, tractament de reintents i
prevenció d'execucions duplicades. Les migracions s'aplicaran de manera controlada.
Els fitxers privats i la configuració operativa utilitzaran recursos accessibles
per totes les instàncies autoritzades. Proveïdors i mecanismes concrets queden
pendents de les necessitats de desplegament.

## Prioritat d'implementació

1. Encapsular el domini existent i introduir validació coherent amb codis d'error.
2. Afegir control de concurrència als fluxos d'edició i proves de transaccions.
3. Ampliar polítiques d'accés i proves d'aïllament de manera incremental.
4. Afegir paginació i índexs a les consultes que ho necessitin.
5. Separar serveis en casos d'ús quan creixi la responsabilitat de cada mòdul.
6. Preparar l'execució de diverses instàncies abans d'habilitar aquest desplegament.

Les comprovacions d'arquitectura i els tests acompanyaran cada increment.
Es prioritzaran domini, validació i concurrència abans d'ampliar titularitats
i economia.

## Criteris d'acceptació

- Les invariants es proven des dels camins públics de construcció i modificació.
- Els casos d'ús es poden provar sense HTTP, EF Core ni PostgreSQL.
- Els repositoris compleixen els seus contractes contra PostgreSQL real.
- Dues edicions amb la mateixa versió produeixen un conflicte controlat.
- Els errors i reintents conserven consistència i eviten duplicar efectes.
- Les proves d'aïllament cobreixen dades de dues comunitats.
- La CI detecta dependències que trenquen els límits acordats entre capes.
- Les llistes paginades tenen límits i ordenació determinista documentats.
- El desplegament amb diverses instàncies valida cookies compartides i tasques coordinades.

## Conseqüències

Aquesta evolució afegeix tipus, validators, proves i contractes explícits.
La inversió inicial facilita revisar les regles, substituir serveis externs
i incorporar nous mòduls amb garanties de consistència.

La implementació serà incremental, amb migracions versionades quan calgui
i preservació del comportament dels clients existents. Les decisions de permisos,
diners i integracions que continuïn obertes es confirmaran amb l'usuari abans
de concretar-les al codi.

# Pilot de gener de 2027 · abast i ordre de treball

## Objectiu confirmat

El responsable necessita el portal web en un entorn de proves a mitjan
gener de 2027 i producció preparada a finals de gener, amb despesa
continguda. El primer ús és l'autogestió de la pròpia comunitat. S'inclouen
els traspassos entre comptes propis perquè es preveu obrir el compte de
reserva. Les ampliacions ajornables es reprenen a partir del febrer.
La primera remesa real continua prevista com a molt aviat per al febrer
de 2027 i requereix validació i autorització independents.

Aquesta priorització orienta el desenvolupament. No certifica que el
producte estigui preparat per a dades reals ni autoritza contractacions.

## Economia disponible

La base `a487512` inclou pressupost, repartiments, quotes i derrames,
rebuts, despeses, importació CSV/XLSX, conciliació manual, devolucions
individuals, abonaments de proveïdors, altres ingressos, tresoreria,
tancament i exportació anual. El circuit SEPA està implementat amb
validacions del pilot pendents. Implementació i proves locals no equivalen
a acceptació operativa.

Tall funcional per al gener: estabilitzar aquest circuit, afegir els
traspassos entre comptes propis i corregir els bloquejos de l'assaig.
El traspàs registra moviments ja realitzats al banc. El principal no és
una despesa ni un altre ingrés de la comunitat. La fase econòmica continua
oberta per als casos pendents, sense exigir implementar-los tots abans
del pilot limitat.

| Pendent | Prioritat proposada i condició |
|---|---|
| Traspassos entre comptes propis | Inclosos al gener per al compte de reserva. Concretar vinculació, dates diferents, anul·lacions i comissions abans d'implementar les regles financeres pendents. |
| Devolucions parcials o agrupades i comissions incloses | Ajornar a partir del febrer si no bloquegen el pilot. Mantenir les operacions sense suport pendents de revisar i definir-ne el tractament abans de registrar-les. |
| Sincronització BBVA o altres bancs | Ajornar. Utilitzar la importació CSV/XLSX existent. |
| Informes addicionals i reobertura excepcional | Ajornar fins que el pilot identifiqui una necessitat concreta. |
| Assaig del circuit ordinari i exportació | Necessari abans de considerar el mòdul apte per al pilot. |

No classificar un traspàs com a despesa o altre ingrés per completar una
conciliació. No ignorar moviments per forçar un tancament. Una excepció
sense suport pot impedir el tancament definitiu segons l'ADR 0048.
El seguiment del saldo de reserva separat continua pendent de validar
amb el pilot i no s'ha de donar per cobert només per disposar de dos comptes.

## Fites i criteris d'acceptació

Dates de referència per planificar, sense donar per superades les
validacions ni comprometre infraestructura no aprovada.

| Fita | Resultat esperat |
|---|---|
| Mitjan gener, referència 15/01/2027 | Portal web accessible en un entorn de proves restringit, amb dades fictícies, alta inicial, circuit econòmic amb traspassos i accés des d'escriptori i mòbil. Separar dades, secrets i configuració de producció. |
| Segona quinzena de gener | Assaig del mes de gestió, correccions bloquejants, restauració comprovada, recuperació d'accés i preparació revisada de les dades inicials. |
| Finals de gener, referència 31/01/2027 | Entorn de producció preparat i validat amb HTTPS, permisos, MFA segons perfil, còpies externes, restauració, supervisió i procediment operatiu. Posada en servei amb dades reals subjecta a autorització explícita. |
| A partir del febrer | Primera remesa real després de les validacions del banc i del pilot. Reprendre les ampliacions ajornades segons necessitat i pressupost. |

La fita es refereix al portal web del pilot. No dona per implementat el
portal específic del propietari descrit a PROJECT.md.

## Ordre d'implementació

1. **Traspassos entre comptes propis.** Dissenyar el cas de compte ordinari
   i compte de reserva amb dos moviments bancaris. Concretar les decisions
   financeres pendents de P1.3 abans de codificar-les. Integrar historial,
   disponible compartit, tresoreria, tancament i exportació, amb controls
   de comunitat, concurrència i exercicis tancats.
2. **Preparació tècnica de producció amb dades fictícies.** Inventariar
   configuració i mancances d'arrencada. Preparar imatges de frontend/API,
   composició de desplegament i procediment de migració. Separar el rol SQL
   de l'aplicació del de migració. Reutilitzar l'arquitectura actual.
3. **Recuperació i accessos.** Assajar còpia i restauració conjunta de base,
   claus i fitxers existents en un entorn aïllat. Preparar còpia externa
   xifrada, recuperació de comptes, correu i MFA dels perfils privilegiats,
   i supervisió mínima. Verificar les mancances abans de refer funcionalitat.
4. **Assaig econòmic d'acceptació.** Reutilitzar l'escenari anual documentat
   i comprovar rebuts, pagaments, pendents, tresoreria i exportació a la
   mateixa data. Registrar els casos bancaris que el pilot utilitzarà i
   resoldre els que siguin bloquejants. Fer una alta inicial fictícia.
5. **Documents privats mínims.** Concretar permisos, conservació i cost
   abans d'implementar. Prioritzar justificants de mandats i factures sobre
   un gestor documental general. Si s'utilitza custòdia externa durant el
   pilot, acordar-ne el procediment i verificar les referències i accessos.
6. **Assaig operatiu i autorització.** Validar configuració, restauració,
   permisos, dades inicials, RGPD i ús amb la comunitat. Autoritzar de
   manera explícita el desplegament i la importació reals. Registrar
   limitacions, responsables i procediment davant incidències.

Incidències completes, portal del propietari, agenda automàtica, juntes
avançades, IA i integracions comercials queden proposats per després del
primer pilot administratiu. La seva prioritat es revisarà segons l'ús.

## Cost i criteris de pas

L'ADR 0050 és una proposta anterior, amb proveïdor i dimensionament pendents
de confirmació. Revisar-ne el cost total abans de contractar, incloent-hi
domini, còpia externa, correu i impostos. Preparar i assajar localment el
desplegament mentre no hi hagi pressupost aprovat. El pilot no depèn
d'obtenir comunitapp.cat i necessita un domini sota control del projecte.

No reduir les garanties financeres, d'aïllament o de recuperació per
complir el calendari. Reduir les funcionalitats habilitades i documentar
els límits. El límit mensual de despesa encara s'ha de concretar abans de
comprometre infraestructura i posada en servei.

El següent increment és concretar el disseny dels traspassos i les decisions
financeres pendents. La preparació local del desplegament pot avançar sense
dependre d'aquestes decisions. No activa cap servei de pagament ni mou
dades del pilot real.

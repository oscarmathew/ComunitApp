# ADR 0042 — Alta guiada de comunitats i plantilles de categories

Decisió acceptada el 14 de desembre de 2026. El catàleg està implementat.
L'assistent complet es reserva per al final de la fase 2.

## Context

Les comunitats comparteixen conceptes habituals de despesa, però cadascuna
ha de conservar els seus noms, l'historial i les regles de repartiment.
L'alta guiada dependrà de la configuració econòmica que encara estem completant.

## Catàleg i importació

- L'administració global manté grups i plantilles amb control de versions.
  Desactivar una plantilla o el seu grup la retira de les noves seleccions.
- Qui administra la comunitat pot seleccionar grups o categories individuals,
  personalitzar els noms i confirmar la importació. També pot començar sense
  categories. L'alta ofereix aquest pas i es pot repetir des d'Economia.
- El fitxer alternatiu admet XLSX d'un sol full o CSV UTF-8 amb coma o punt i
  coma. La columna «Nom» és obligatòria i «Descripció» és opcional. El límit
  és de 2 MB i 200 files de dades. La previsualització no escriu res.
- La còpia local conserva l'identificador de plantilla quan en té. Ni els
  canvis globals ni les reimportacions sobreescriuen les dades locals.
  S'ometen coincidències per nom normalitzat o per origen dins la comunitat.
  Un fitxer sense identificadors només permet comparar els noms.
- La confirmació comprova permisos i vigència de les plantilles al servidor.
  Les altes i les primeres revisions comparteixen transacció. Si una plantilla
  seleccionada ha canviat, cal tornar a revisar la selecció. Importar categories
  no crea moviments, regles de repartiment ni assignacions bancàries.

## Assistent obligatori previst

L'alta de cada comunitat nova obrirà un assistent a pantalla completa sense
barra lateral. El servidor desarà el progrés per comunitat i permetrà reprendre
el procés en tornar-hi. Fins a l'activació, l'accés a aquella comunitat tornarà
a l'assistent. Es podrà sortir al llistat, retrocedir i ajornar passos opcionals.

Ordre proposat dels passos amb progrés visible i validació per pas.

1. Dades generals.
2. Finques.
3. Persones i titularitats.
4. Model de coeficients i valors.
5. Càrrecs de la junta.
6. Comptes bancaris.
7. Categories amb el mateix importador opcional.
8. Regles de repartiment i exempcions.
9. Pressupost i fons de reserva.
10. Quotes i periodicitat.
11. Invitacions.
12. Resum de pendents i activació explícita.

Es reutilitzaran els controls, serveis i permisos de cada mòdul. Només
l'administració global podrà crear comunitats i nomenar administradors locals.
L'estat previst evolucionarà d'esborrany a configuració i finalment a activa.
Abans d'implementar-lo caldrà acordar els requisits mínims d'activació i el
tractament de les comunitats existents. Aquest increment no en bloqueja cap.

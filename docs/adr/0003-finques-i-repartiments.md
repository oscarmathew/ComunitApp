# ADR 0003 · Finques i regles de repartiment

Estat acceptat. Revisió del 5 de desembre de 2026.

## Finques

Cada finca pertany a una comunitat i utilitza la clau composta CommunityId/Id.
Les futures relacions entre dades comunitàries inclouran la comunitat a la clau
forana. Les consultes i escriptures inclouen el CommunityId de la ruta.

La finca es representa amb l'entitat Property i l'enumeració PropertyKind,
amb valors Residential i Commercial. La persistència conserva aquests noms
com a text i una restricció PostgreSQL delimita els valors admesos.

La construcció i el mètode ChangeDetails protegeixen el nom i el tipus.
El nom es desa retallat i té un màxim de 100 caràcters. El domini restringeix
la mutació directa. Version participa en la concurrència optimista definida
a l'ADR 0006.

L'API exposa llista, consulta per ID, alta i edició. Els permisos segueixen
la matriu de l'ADR 0002. Les altes comproven el permís dins de la sentència
d'inserció. Les edicions comproven comunitat, administració i versió en SQL.

## Repartiments

Els repartiments econòmics admetran configuració per coeficient o a parts
iguals. Les regles tindran vigència, participants elegibles i exempcions
quan el cas d'ús ho requereixi. Les regles d'una comunitat es desaran com
a configuració pròpia.

Els coeficients i les regles econòmiques s'incorporaran amb l'històric
corresponent. Una obligació consolidada conservarà una instantània del
repartiment aplicat. La política d'arrodoniment, el tractament de residus
i les regles concretes del pilot es confirmaran abans dels càlculs.

La gestió de finques actual conserva aquesta evolució separada del seu
nom i tipus. Els requisits econòmics detallats es mantenen a PROJECT.md.

## Verificació

Les proves de contracte amb PostgreSQL cobreixen lectura, alta, edició,
filtres, pàgines disjuntes, accessos creuats per ID, permisos revocats i
versions concurrents. La migració conserva les finques preexistents.
Angular envia la versió llegida i gestiona els conflictes.

[Permisos](0002-identitat-i-pertinenca.md) ·
[Concurrència i paginació](0006-escalabilitat-testabilitat-solid.md).

El model configurable i el seu historial es concreten a [ADR 0011](0011-model-coeficients.md).

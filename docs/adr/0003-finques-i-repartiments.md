# ADR 0003 · Finques i repartiments

Cada finca pertany a una comunitat. La clau composta CommunityId/Id permetrà
que les futures relacions incloguin la comunitat i impedeixin referències
creuades. L'API restringeix les consultes també pel CommunityId de la ruta.

Els administradors locals gestionen les finques. Els membres i els administradors
globals poden consultar-les seguint el mateix criteri d'accés de les comunitats.
Aquest increment reutilitza el patró de permisos de les dades generals.

La finca té nom i tipus habitatge/local. Els coeficients i les regles econòmiques
s'incorporaran amb vigència temporal. L'usuari confirma que el repartiment pot
ser per coeficient o a parts iguals. Les regles, els participants i les exempcions
es definiran a la fase econòmica.

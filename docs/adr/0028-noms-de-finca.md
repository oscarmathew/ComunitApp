# ADR 0028 · Noms de finca únics per comunitat

Les finques poden compartir nom entre comunitats. Dins una mateixa comunitat, un nom queda reservat també quan la finca s’arxiva perquè el mateix nom segueixi identificant la finca a l’historial i es pugui restaurar.

En aplicar la migració, PostgreSQL agrupa els noms amb la mateixa clau normalitzada mitjançant `lower(btrim(Name))`. La reserva manté el nombre de finques que ja tenen aquella clau. Les altes i els canvis a una clau diferent han d’adquirir una reserva única en la mateixa transacció que l’escriptura de la finca. En corregir un duplicat antic es redueix el recompte de la reserva anterior. El nom queda disponible quan en surt l’última finca. Les finques preexistents conserven la seva identitat i les relacions associades.

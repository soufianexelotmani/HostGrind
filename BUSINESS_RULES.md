# Règles métier et financières

## Finance — règle prioritaire
NetPlatformRevenue = GrossRevenue - PlatformFees. Trois modes exclusifs : brut + frais réels, brut + taux frais, net direct. En net direct, brut/frais inconnus restent null (pas zéro fictif), aucune double déduction. ManagerCommission = NetPlatformRevenue × taux historique / 100. OwnerProfit = NetPlatformRevenue - ManagerCommission - charges propriétaire. Commission par bien configurable, défaut 20 %, indépendante des charges. Calcul backend decimal, arrondi au centime explicite et déterministe (proposition AwayFromZero), répartir reliquat pour conserver totaux. Aucun calcul JS faisant autorité.

Exemple validé : net 14 000 MAD, charges 100, commission 2 800, bénéfice 11 100. Net 14 000 et charges 500 => bénéfice 10 700, commission 2 800. Si manager encaisse tout et avance 500 personnellement : remboursement 500, manager reçoit 3 300 au total, propriétaire reçoit 10 700. Si propriétaire paie lui-même 500 : propriétaire reçoit 11 200, bénéfice économique 10 700. Si charges payées depuis recettes : manager reçoit 2 800, propriétaire 10 700. Ces exemples supposent encaissement complet et aucun versement précédent.

## Encaissements et soldes
Distinguer revenu acquis, argent encaissé, charge engagée, charge payée, commission due/payée, avance et remboursement, versement propriétaire. Chaque paiement identifie bénéficiaire manager/owner ; chaque charge payée identifie source (manager personnel, propriétaire personnel, recettes locatives). Ne jamais comptabiliser remboursement comme nouvelle charge. Journal des mouvements réels, pas comptabilité double. Solde de règlement calculé à partir des fonds réellement détenus et obligations : ventiler paiements reçus directement par owner, commissions dues, avances non remboursées, dépenses déjà réglées, versements antérieurs ; ne pas payer des fonds non encaissés. Afficher bénéfice et solde séparément. Pour cas mixtes, implémenter un tableau de rapprochement testable ; demander validation si une règle de règlement reste ambiguë. Aucun transfert bancaire automatique. Versements manuels avec montant, date, mode, référence, allocations, historique. Contrôler cumul et idempotence.

## Clôtures
Répartition proportionnelle aux nuitées (intervalle [arrivée,départ[). 28 nov–5 déc, 7 000 net => 3 000 nov, 4 000 déc ; commission 600/800 à 20 %. Snapshot du taux à la confirmation via le taux effectif de CommissionRateHistory. Toute modification ultérieure des dates ou des prix conserve le taux capturé. La date de référence est la date civile de confirmation en Africa/Casablanca. Charges à date d'engagement, même impayées. Clôture mensuelle manuelle manager par bien, snapshot lignes et totaux, verrou définitif. Corrections/annulations tardives par ajustement signé dans période ouverte, lié à origine ; jamais réécrire historique. Reporter déficit de règlement au mois suivant sans répéter charges ni modifier bénéfice de la nouvelle période. Afficher prévisionnel vs clôturé. Empêcher double clôture, double allocation, double remboursement. Les revenus des séjours futurs ne sont pas acquis ; préciser traitement des séjours en cours à la date de clôture. Les frais d'annulation retenus et remboursements ajustent revenu/commission ; date de reconnaissance des frais hors nuitées à confirmer (proposition : date d'annulation, régularisation si clôturée).

## Réservations
Saisie manuelle uniquement pour Airbnb, Booking.com et Direct. Référence interne unique et référence externe facultative. Dates de séjour civiles [arrivée, départ[, départ strictement après arrivée. Vérifier les conflits avec réservations et blocages dans la même transaction. Enregistrer les paiements partiels, motifs d’annulation et remboursements. Aucun paiement en ligne. Prix direct proposé selon la priorité personnalisé > saisonnier > weekend > base, modifiable explicitement. Pour les plateformes externes, saisir les montants réels. Owner consulte ses seuls biens avec les données strictement nécessaires.

Décisions approuvées au checkpoint 6.0

1. Une réservation Pending bloque immédiatement la disponibilité.
2. En V1, un Manager autorisé fait expirer ou libère manuellement une réservation Pending. Aucun traitement automatique d’expiration n’est requis.
3. À la confirmation, capturer le taux effectif issu de CommissionRateHistory.
4. Une modification des dates ou du prix après confirmation conserve le taux d’origine.
5. Le départ et l’arrivée le même jour sont autorisés. Le nettoyage et l’état opérationnel restent indépendants de la disponibilité de réservation.
6. Rejeter la réservation si adultes et enfants dépassent la capacité maximale du bien.
7. Préserver l’historique des séjours terminés. Une correction doit suivre une procédure explicite, autorisée et auditée.
8. Une réservation NoShow peut libérer les nuits restantes uniquement sur approbation explicite d’un Manager.

Décisions complémentaires approuvées au checkpoint 6.1

- Seuls les biens Active acceptent de nouvelles réservations. Inactive et Archived les refusent. NeedsCleaning et les autres états opérationnels sont indépendants. Un blocage explicite rend des dates indisponibles.
- Fuseau métier Africa/Casablanca. Réservation le jour même et départ/arrivée le même jour permis. La saisie historique est autorisée sous réserve de conflits, d’autorisation, d’audit et de clôtures immuables. Le parcours historique complet doit être approuvé avant implémentation. Aucun horodatage de confirmation historique ne doit être inventé.
- L’expiration manuelle de Pending passe à Cancelled avec le motif PendingExpired. Conserver la réservation, la date de libération, le motif et le Manager. Aucun job d’expiration en V1.
- Seule une réservation Pending peut changer de bien. Un transfert après confirmation nécessite un parcours distinct approuvé.
- Capturer le taux effectif selon la date civile de confirmation à Casablanca. Un Pending non confirmé demeure sans taux capturé. Préserver les snapshots existants et ne pas recalculer le taux lors des changements de dates ou de prix.
- La libération des nuits non utilisées après NoShow ou départ anticipé est explicite et réservée au Manager autorisé. Préserver dates contractuelles et heures réelles, enregistrer la date effective et l’audit, contrôler les limites du séjour et l’occupation réelle. Aucune modification automatique des prix, remboursements ou commissions. Faire approuver les exceptions ambiguës avant de les traiter.
- FullCalendar Standard est approuvé pour les vues classiques et une grille Angular pour une ligne par bien. Aucun module Premium. L’interface calendrier relève du checkpoint 6.3.

Les exceptions restantes et les limites des workflows sont détaillées dans [les règles de réservation](docs/RESERVATION_BUSINESS_RULES.md).

Décisions approuvées au checkpoint 6.2

1. Parcours distinct pour un séjour historique, avec dates réelles, justificatif des montants et audit complet.
2. Pour ce parcours, rechercher le taux à la date réelle de confirmation saisie par le Manager. Aucune date de substitution.
3. Créer en Pending ou directement en Confirmed via la même logique de confirmation, au sein d'une transaction.
4. Proposer les prix par nuit des réservations Direct via le tarif du bien. Autoriser une substitution explicite.
5. Saisir les montants réels Airbnb ou Booking.com. Conserver la distinction entre nuits saisies et nuits réparties.
6. Conserver les prix des nuits inchangées, proposer les nouvelles nuits et laisser les anciennes révisions consultables.
7. Suggérer les voyageurs par e-mail ou téléphone normalisés. Le Manager choisit. Aucun rapprochement automatique.
8. Exiger l'unicité de la référence externe facultative par organisation et source dans SQL Server.
9. Réserver les extensions et départs anticipés CheckedIn aux actions dédiées du checkpoint 6.4.
10. Accepter le brut moins les frais ou le net direct. Conserver les montants inconnus à null.

La répartition des centimes résiduels attribue un centime à chaque nuit non renseignée, de la plus ancienne à la plus récente, après division en centimes entiers. Ce calcul décrit le prix accepté. Le montant de commission de réservation est arrondi au centime, à mi-distance en s'éloignant de zéro. Les règles d'allocation comptable restent au checkpoint financier. En historique, accepter uniquement les séjours terminés sur un bien Active, selon sa capacité actuelle, avec date réelle de confirmation et PDF privé conforme à la politique d'analyse. Une date connue sans heure reste une date.

## Cycle de séjour (6.4)

- Pour un NoShow ou un départ anticipé, le Manager choisit de maintenir la retenue ou de libérer les nuits à partir de la date métier Africa/Casablanca du jour ou d’une date admissible ultérieure avant le départ contractuel. Conserver les nuits écoulées, les dates contractuelles, les horaires réels et les données financières. Enregistrer le motif, la date d’effet, l’acteur et l’heure d’enregistrement dans la transaction protégée par le verrou du bien. Après la fin du séjour, un NoShow exige un motif et ne libère aucune nuit.
- Une prolongation touchant un séjour avec des nuits clôturées est admise uniquement si les nuits ajoutées sont ouvertes et que les montants, allocations et commissions historiques restent intacts. Rejeter avec un conflit métier lorsque le modèle ne garantit pas cette préservation. Conserver le taux de commission initial et exiger l’acceptation explicite des nouveaux prix.

## Calendrier et blocages de dates (6.3)

1. Le calendrier Manager s’ouvre sur une grille de 30 jours consécutifs, avec une ligne par bien et la date métier Africa/Casablanca comme point de départ.
2. Sélectionner une période disponible ouvre le formulaire de réservation existant avec le bien et les dates préremplis. La création exige la validation explicite du formulaire.
3. Le glisser-déposer et le redimensionnement des réservations sont désactivés. Toute modification passe par le formulaire de révision autorisé.
4. Les motifs de blocage manuel sont `Maintenance`, `OwnerUse`, `Unavailability`, `Renovation` et `Other`, traduits en français, anglais et arabe.
5. Les conflits entre réservations et blocages et entre blocages restent stricts sous le verrou SQL partagé. Aucun forçage.
6. Les blocages peuvent être modifiés dans les limites autorisées et annulés avec audit. Le dossier historique est conservé sans suppression physique.
7. Un blocage exige une date de début et une date de fin exclusive. Une prolongation future passe par la modification autorisée.
8. La couleur indique la source de réservation. Le statut et le motif de blocage disposent de libellés ou d’indicateurs accessibles distincts.
9. Les réservations annulées sont masquées par défaut et affichables sur demande. Le filtre ne modifie ni la disponibilité ni la protection des nuits historiques.
10. Le serveur calcule les arrivées prévues, les départs prévus et les nombres de biens occupés, disponibles et bloqués à la date sélectionnée.
11. La création rétroactive de blocages est interdite selon la date métier Africa/Casablanca. Les blocages historiques existants sont conservés.
12. Chaque blocage concerne exactement un bien. La création groupée est hors périmètre V1.

Précisions approuvées pour 6.3. Les biens occupés comptent les nuits Confirmed ou CheckedIn et les nuits historiques effectivement occupées. Les nouveaux blocages sont admis sur les biens Active ou Inactive. Un changement ou une annulation de blocage en cours conserve les nuits écoulées et peut libérer des dates à partir d’aujourd’hui, heure métier Africa/Casablanca.

## Charges et opérations
Catégories personnalisables (eau, électricité, internet, nettoyage, linge, maintenance, mobilier, consommables, syndic, assurance, taxes, autres). Charge récurrente créée automatiquement en Draft, confirmation manager avec justificatif obligatoire. Paiements partiels, échéances, alertes dues ; une charge par bien. Pas de fournisseur dédié, charge commune ou dépense interne. Annulation/ajustement tracés. Nettoyage auto après checkout confirmé, unique par réservation ; nettoyage manuel possible. Checklist snapshot du modèle ; intervenants nom/tel/spécialité sans login. Maintenance simple, tâches manuelles/auto liste/Kanban/calendrier ; photos optionnelles, charge liée créée après confirmation avec justificatif. Manager décide blocage. Statut opérationnel indépendant du statut réservation.

## Demandes et KPI
Owner crée demandes maintenance, justificatif, versement, blocage, modification bien, autre ; messages et historique ; manager traite et approuve/rejette, applique action explicitement. Notifications internes + email sans détails sensibles. Occupation = nuits occupées / nuits commercialisables hors blocages ; si dénominateur 0, N/A. Distinguer occupation réalisée et réservée ; pas ADR/RevPAR en V1. Agréger ratio par somme numérateurs/dénominateurs, pas moyenne brute. Filtres jour/semaine/mois/trimestre/année/personnalisé, bien/owner/source selon droits ; comparaisons période précédente/année précédente/biens/sources. Rapports manuels PDF/Excel : mensuel, propriétaire, réservations, charges, occupation, commissions, annuel. Afficher données inconnues comme telles, pas zéro inventé.

## Tests d'acceptation
Tester tous exemples ci-dessus, taux historique, net direct, arrondis, cross-month, encaissements mixtes, impayés, remboursements partiels, déficit reporté, clôture immuable, concurrence réservations et versements, absence de duplication jobs, isolation owner/tenant, exports identiques aux données autorisées. Documenter les hypothèses non validées avant usage réel.

## Rejeu des annulations de réservation

Un manager autorisé peut rejouer l’annulation enregistrée. Un contenu matériel équivalent après normalisation renvoie HTTP 200 et l’annulation existante, y compris avec la version d’origine. Un contenu divergent renvoie HTTP 409 `idempotency_conflict`. Une première tentative avec une version obsolète renvoie HTTP 409 `availability_stale`. Le rejeu préserve les écritures financières, la disponibilité et l’audit. Les annulations historiques sont comparées avec les informations effectivement conservées, sans reconstitution des données manquantes. Voir le [contrat API financier](docs/RESERVATION_FINANCIAL_API.md).

## Clarifications approuvées pour la finalisation 6.5.2-E.6

Pour une réservation direct-net, le revenu économique net enregistré ne détermine pas le montant dû par le client. Le brut, les frais de plateforme, le montant dû, le solde à encaisser et le montant à rembourser restent inconnus tant qu’aucune opération approuvée ne les établit. Une annulation peut établir un montant dû avec son montant retenu. Les encaissements et règlements nécessitant un montant dû connu sont refusés tant que celui-ci est inconnu. Les mouvements historiques sont conservés.

Pour un montant dû connu, des encaissements effectifs positifs entièrement remboursés donnent le statut Refunded. Un remboursement effectif partiel donne PartiallyRefunded, même si l’obligation de remboursement est soldée. Un montant dû nul sans encaissement ni remboursement donne Paid.

### Restrictions V1 approuvées pour la clôture E.6

- Un paiement lié à un remboursement actif explicitement associé ne peut être ni annulé ni corrigé par remplacement. Le paiement, le remboursement, leur lien, les montants, le statut et l’audit d’origine sont conservés. La réaffectation contrôlée des remboursements est reportée à la Phase 7.
- Une nouvelle demande PlatformPayout doit déclarer explicitement `NewGuestReceipt`. `ExistingFundsTransfer` est refusé sur l’endpoint d’encaissement, car aucun registre de transfert n’existe en V1. L’intention est contrôlée à la requête et n’est pas stockée. Les paiements historiques sans intention restent rejouables. Une déclaration `NewGuestReceipt` reste une assertion de l’utilisateur ; la réconciliation externe et les transferts contrôlés relèvent de la Phase 7.

La clôture E.7 a exécuté la régression SQL complète (171/171, aucun échec ni ignoré) sans modifier ces règles ni le schéma. L’interface financière Angular complète et sa localisation FR/EN/AR restent des travaux obligatoires des checkpoints 6.5.3 à 6.5.5 ; ils ne sont pas reportés en Phase 7.

## Owner API privacy — approved decisions 6.6.1-A (O01–O04)

- **O01 — API contract separation.** Manager-specific DTOs are not exposed to Owners. Manager-private read endpoints are restricted to their intended authorized roles (Manager / explicitly authorized Super Admin). Owners use minimized Owner projections (`OwnerReservation*`, `OwnerPaymentView`, `OwnerRefundView`, `OwnerCancellationView`, `OwnerLifecycle*`, shared safe `FinancialSummaryView`, minimized `CalendarView`/`CalendarBlockEvent`). Shared endpoints may remain shared only when the complete response contract satisfies Owner policy. Existing Manager and explicitly authorized Super Admin behavior is preserved. No raw EF entities; no financial recalculation.
- **O02 — Guest privacy.** Owner V1 may see authorized reservation reference, booking source, property, stay dates, nights, adult/child counts, reservation status, relevant financials. Owner V1 must not receive guest names, phone numbers, email addresses, personal addresses, identity documents, private guest notes, or other unnecessary guest personal information. No expansion of guest visibility.
- **O03 — Operational confidentiality.** Owners may see relevant lifecycle events, dates, statuses and approved financials. Owners must not receive internal actor identifiers (`recordedBy`, `confirmedBy`, `availabilityReleasedBy`, `historicalEnteredBy`, `actorId`, `initiatedBy`, `resolvedBy`), private Manager notes, security metadata, internal concurrency metadata (`rowVersion`/`version`/fingerprint), financial recovery intent (`PreparedIntent`, `idempotencyKey`, `result`, `evidenceFileId`, `clientRequestId`), or internal storage metadata (`storageKey`, `contentHash`, `uploaderId`, raw `evidenceFileId`).
- **O04 — Shared endpoints.** Shared read endpoints (`GET .../calendar`, `GET .../calendar/summary`, `GET .../financial-summary`, `GET .../payments/{paymentId}/evidence`, `GET .../refunds/{refundId}/evidence`, `GET .../evidence`) may remain shared only when authorization and returned content satisfy Owner policy. No document-visibility expansion. Owner operationalDetails always disabled; client parameters cannot enable Manager-only details; no `OwnerId` broaden; filters only narrow authorized scope; calendar read-only; evidence no-store + nosniff; `GET /calendar-blocks/{id}` Manager-only; `GET /evidence` (historical) Manager-only; Owner cannot upload financial evidence; authorization does not sanitize PDF contents. See `docs/PHASE_06_6_1_A_OWNER_PRIVACY_HARDENING.md`.

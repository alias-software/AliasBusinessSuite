# Questions pour l'expert-comptable : devis et TVA

ALIAS développe un logiciel de gestion commerciale destiné à des entreprises marocaines. Sa première version permet d'établir des **devis**. Elle n'émet ni factures, ni avoirs, ni écritures comptables.

Nous avons retenu des réglages provisoires, utilisés uniquement avec des données fictives. Nous vous demandons de les confirmer ou de les corriger **par écrit**. Tant que ce n'est pas fait, le logiciel ne peut pas émettre de devis réel avec ces réglages.

**Comment répondre :** pour chaque question, indiquez « confirmé » ou la correction, avec la référence du texte applicable si possible. Date souhaitée : **31 janvier 2027**.

## 1. Codes et taux de TVA

| Code | Taux | Nature | Motif à indiquer sur la ligne |
|---|---|---|---|
| TVA20 | 20 % | taxable | non |
| TVA10 | 10 % | taxable | non |
| EXO | sans TVA | exonéré | obligatoire |
| HORS | sans TVA | hors champ | facultatif |

1. Ces codes et ces taux suffisent-ils en 2027 ? D'autres taux restent-ils applicables à certains produits ou services ?
2. Depuis quelle date chaque taux s'applique-t-il ? Faut-il aussi enregistrer d'anciens taux ?
3. Faut-il distinguer l'exonération avec droit à déduction et l'exonération sans droit à déduction ?
4. Le logiciel doit-il traiter la vente en suspension de taxe et l'exportation séparément de EXO ? Comment les présenter ?

## 2. Mentions d'exonération et de hors champ

5. Quel libellé exact faut-il imprimer pour chaque cas d'exonération courant ?
6. Une ligne « hors champ » doit-elle aussi porter un motif obligatoire ?
7. Les montants hors champ doivent-ils être compris dans le total HT, ou présentés à part ? Aujourd'hui, ils sont compris dans le total HT, avec une ligne distincte dans le récapitulatif de TVA.

## 3. Calcul et arrondis

Méthode provisoire :

- chaque ligne est calculée puis arrondie au centime ;
- la remise globale est répartie entre les codes de TVA, en proportion de leurs montants ;
- la TVA est calculée et arrondie **une seule fois par code**, et non ligne par ligne ;
- un demi-centime est arrondi au centime supérieur.

**Exemple à vérifier**

| Ligne | Quantité × prix unitaire (MAD) | Remise | Code | Net HT |
|---|---|---|---|---|
| 1 | 3 × 1 250,0000 | 10 % | TVA20 | 3 375,00 |
| 2 | 7 × 33,3330 | non | TVA20 | 233,33 |
| 3 | 2,500 × 480,0000 | non | TVA10 | 1 200,00 |
| 4 | 1,125 × 213,3333 | non | TVA10 | 240,00 |
| 5 | 1 × 500,0000 | non | EXO | 500,00 |
| 6 | 2 × 75,5000 | non | HORS | 151,00 |
| | | | **Sous-total** | **5 699,33** |

Remise globale de 5 % : 284,97.

| Code | Net HT | Part de la remise | Base | TVA |
|---|---|---|---|---|
| TVA20 | 3 608,33 | 180,42 | 3 427,91 | 685,58 |
| TVA10 | 1 440,00 | 72,00 | 1 368,00 | 136,80 |
| EXO | 500,00 | 25,00 | 475,00 | sans |
| HORS | 151,00 | 7,55 | 143,45 | sans |
| **Total** | **5 699,33** | **284,97** | **5 414,36** | **822,38** |

Total HT 5 414,36 + TVA 822,38 = **total TTC 6 236,74 MAD**.

8. Ce résultat est-il correct, au centime près ?
9. La méthode d'arrondi (une fois par code) est-elle acceptable, ou faut-il arrondir la TVA ligne par ligne ?
10. La répartition de la remise globale entre les codes de TVA est-elle correcte, y compris sur les lignes exonérées et hors champ ?
11. Pouvez-vous nous donner deux ou trois exemples réels, sans nom de client, avec le résultat que vous attendez ?

## 4. Changement de taux

12. Le devis utilise le taux en vigueur à sa **date d'émission**. S'il est accepté après un changement de taux, peut-il garder l'ancien, ou faut-il émettre un nouveau devis ?

## 5. Numérotation

Un devis reçoit son numéro à l'émission, par exemple `DEV-2027-00001`. La numérotation est continue, par société, et repart à 1 chaque année. Un brouillon n'a pas de numéro. Un devis annulé garde le sien.

13. Ce format et le redémarrage annuel conviennent-ils ? Une numérotation continue est-elle obligatoire pour des devis ?
14. Un devis révisé garde son numéro, avec la mention « rév. 1 ». Est-ce acceptable, ou faut-il un nouveau numéro ?

## 6. Contenu du document

15. Quelles mentions sont obligatoires sur un devis (ICE, IF, RC, patente, CNSS, capital, adresse, durée de validité) ? Pour l'émetteur et pour le client ?
16. Les articles 99, 145 et 211 du Code général des impôts s'appliquent-ils à un devis, ou seulement à la facture ? Que faut-il en retenir pour le logiciel ?
17. Pour un devis en euros ou en dollars, faut-il aussi afficher la contre-valeur en dirhams ou le cours utilisé ?
18. Le montant total doit-il être écrit en toutes lettres ?

## 7. Conservation

19. Un devis émis fait-il partie des documents à conserver dix ans ? Est-ce différent s'il a été accepté, refusé ou annulé ? À partir de quelle date compter ?

## Validation

| | |
|---|---|
| Nom et qualité | |
| Date | |
| Référence du courrier ou de l'avis | |
| Signature | |

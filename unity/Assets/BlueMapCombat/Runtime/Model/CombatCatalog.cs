using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Foundation;
using BlueMapMigration.Inventory;
using UnityEngine;
namespace BlueMapMigration.Combat
{
 public sealed class CombatCatalog
 {
  readonly FoundationValue source,rules;
  public FoundationValue Oracle=>source;public FoundationValue Catalogs=>rules;
  public CombatCatalog(){source=FoundationOracleCache.Plain(FoundationOracleCache.Combat)??throw new FormatException("Missing original combat oracle");if(source.Require("schema").AsString()!="bluemap.combat.source-oracle.v1"||source.Require("personalSavesUsed").AsBool())throw new FormatException("Invalid original combat reference");rules=FoundationOracleCache.DerivedFrom(source,"combat.catalogs",oracle=>InventoryModelChecks.DecodeOrdered(oracle.Require("catalogsOrdered")));}
 }
}

// Every [HarmonyPatch] target of a mod exists in the game, with the argument names the patch asks for.
using Mono.Cecil; using System.Linq; using System; using System.IO; using System.Collections.Generic;
var dirs=args.Skip(1).ToArray(); var r=new DefaultAssemblyResolver(); foreach(var d in dirs) r.AddSearchDirectory(d);
var m=ModuleDefinition.ReadModule(args[0],new ReaderParameters{AssemblyResolver=r}); int n=0,bad=0;
IEnumerable<CustomAttribute> H(ICustomAttributeProvider p)=>p.CustomAttributes.Where(a=>a.AttributeType.Name=="HarmonyPatch");
foreach(var t in m.Types.SelectMany(t=>t.NestedTypes.Prepend(t))) foreach(var p in t.Methods){
  var at=H(t).Concat(H(p)).SelectMany(a=>a.ConstructorArguments).ToList(); var ty=at.LastOrDefault(a=>a.Value is TypeReference).Value as TypeReference; var nm=at.LastOrDefault(a=>a.Value is string).Value as string; var kind=at.FirstOrDefault(a=>a.Type.Name=="MethodType");
  if(ty==null||nm==null||p.IsConstructor||p.Name.StartsWith("<")||!(p.HasCustomAttributes||new[]{"Prefix","Postfix","Finalizer"}.Contains(p.Name))) continue;
  if(kind.Value is int k&&k==1) nm="get_"+nm; var d=ty.Resolve(); var c=d?.Methods.Where(x=>x.Name==nm).ToList()??new(); n++;
  var why=c.Count!=1?$"{c.Count} methods":string.Join(",",p.Parameters.Where(x=>!x.Name.StartsWith("__")&&!c[0].Parameters.Any(y=>y.Name==x.Name)).Select(x=>x.Name)); if(why!=""){bad++;} Console.WriteLine($"{(why==""?"ok ":"BAD")} {ty.Name}.{nm} <- {t.Name}.{p.Name} {why}"); }

// Every method and field of the game that the mod uses exists there too (the build only saw a copy with everything made public).
int seen=0; foreach(var x in m.GetMemberReferences()){ seen++; object found=null; try{ found=x is MethodReference q?q.Resolve():((FieldReference)x).Resolve(); }catch(AssemblyResolutionException e){ if(e.AssemblyReference.Name is "netstandard") continue; Console.WriteLine("BAD "+e.Message); } if(found==null&&x.DeclaringType.Scope.Name!="netstandard"&&!x.DeclaringType.IsArray){ bad++; Console.WriteLine("BAD "+x.FullName+" in "+x.DeclaringType.Scope.Name); } }
Console.WriteLine($"{n} patches, {seen} members, {bad} bad"); return bad;

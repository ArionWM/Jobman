using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

if (args.Length != 2)
{
	Console.Error.WriteLine("Kullanim: VerifyJobManPackages <nupkg-klasoru> <beklenen-surum>");
	return 1;
}
string packageDirectory = args[0];
Version expectedVersion = Version.Parse(args[1]);
string[] packageFiles = Directory.GetFiles(packageDirectory, "*.nupkg");
if (packageFiles.Length == 0)
{
	Console.Error.WriteLine("Dogrulanacak nupkg bulunamadi.");
	return 1;
}
List<string> errors = new List<string>();
foreach (string packageFile in packageFiles.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
{
	VerifyPackage(packageFile, expectedVersion, errors);
}
if (errors.Count > 0)
{
	foreach (string error in errors)
	{
		Console.Error.WriteLine(error);
	}
	return 1;
}
Console.WriteLine($"Paket surum dogrulamasi tamam: {expectedVersion}");
return 0;

/// <summary>
/// Bir Jobman paketindeki nuspec surumunu, assembly surumlerini ve Jobman referanslarini kontrol eder.
/// </summary>
/// <param name="packageFile">Kontrol edilecek nupkg yolu.</param>
/// <param name="expectedVersion">JobManGlobalAssemblyInfo.cs kaynakli beklenen surum.</param>
/// <param name="errors">Bulunan uyumsuzluklarin yazildigi liste.</param>
static void VerifyPackage(string packageFile, Version expectedVersion, List<string> errors)
{
	string packageName = Path.GetFileName(packageFile);
	using ZipArchive archive = ZipFile.OpenRead(packageFile);
	ZipArchiveEntry? nuspecEntry = archive.Entries.FirstOrDefault(entry => entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
	if (nuspecEntry == null)
	{
		errors.Add($"{packageName}: nuspec yok.");
		return;
	}
	using Stream nuspecStream = nuspecEntry.Open();
	XDocument nuspec = XDocument.Load(nuspecStream);
	XNamespace ns = nuspec.Root?.Name.Namespace ?? XNamespace.None;
	string? packageVersionText = nuspec.Root?.Element(ns + "metadata")?.Element(ns + "version")?.Value;
	if (!Version.TryParse(packageVersionText, out Version? packageVersion) || packageVersion != expectedVersion)
	{
		errors.Add($"{packageName}: paket surumu '{packageVersionText}', beklenen '{expectedVersion}'.");
	}
	foreach (ZipArchiveEntry entry in archive.Entries.Where(item => item.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
	{
		string fileName = Path.GetFileName(entry.FullName);
		if (!fileName.StartsWith("JobMan", StringComparison.OrdinalIgnoreCase))
		{
			continue;
		}
		using Stream dllStream = entry.Open();
		using MemoryStream buffer = new MemoryStream();
		dllStream.CopyTo(buffer);
		buffer.Position = 0;
		using PEReader peReader = new PEReader(buffer);
		MetadataReader metadataReader = peReader.GetMetadataReader();
		AssemblyDefinition assemblyDefinition = metadataReader.GetAssemblyDefinition();
		string assemblyName = metadataReader.GetString(assemblyDefinition.Name);
		Version assemblyVersion = assemblyDefinition.Version;
		if (assemblyVersion != expectedVersion)
		{
			errors.Add($"{packageName}: {assemblyName} assembly surumu {assemblyVersion}, beklenen {expectedVersion}.");
		}
		foreach (AssemblyReferenceHandle referenceHandle in metadataReader.AssemblyReferences)
		{
			AssemblyReference reference = metadataReader.GetAssemblyReference(referenceHandle);
			string referenceName = metadataReader.GetString(reference.Name);
			if (!referenceName.StartsWith("JobMan", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (reference.Version != expectedVersion)
			{
				errors.Add($"{packageName}: {assemblyName} -> {referenceName} {reference.Version}, beklenen {expectedVersion}.");
			}
		}
	}
}

using Dexarium.Completion;
using Dexarium.Domain;
using Dexarium.Engine;

public class FormCollectionTests
{
    static NationalSpecies Species(int number,params SpeciesForm[] forms)=>new(number,$"Species {number}",1,forms);

    [Fact]
    public void HidesSpeciesWithoutEligibleAlternateFormsOrGenderAppearances()
    {
        var plain=Species(1,new SpeciesForm(0,"Standard",null));
        var alternate=Species(2,new SpeciesForm(0,"Standard",null),new SpeciesForm(1,"Regional","regional"));
        var identicalGender=Species(3,new SpeciesForm(0,"Standard",null));
        var distinctGender=Species(4,new SpeciesForm(0,"Standard",null,true));
        var dex=new LivingDex([plain,alternate,identicalGender,distinctGender],[],DexMode.Forms);

        var groups=dex.FilterForms();

        Assert.Equal(new[]{2,4},groups.Select(g=>g.Species.Number));
        Assert.Equal(2,groups.Single(g=>g.Species.Number==2).Items.Length);
        Assert.Equal(new[]{"Male","Female"},groups.Single(g=>g.Species.Number==4).Items.Select(i=>i.Gender));
    }

    [Fact]
    public void ShowsCollectedAndMissingFormsAndDistinctGenderStatusesTogether()
    {
        var species=Species(2,new SpeciesForm(0,"Standard",null),new SpeciesForm(1,"Regional","regional"));
        var gendered=Species(4,new SpeciesForm(0,"Standard",null,true));
        Specimen[] specimens=[new(2,null,false,"Base","Bank"),new(4,null,false,"Male","Save",Gender:"Male")];
        var dex=new LivingDex([species,gendered],specimens,DexMode.Forms);

        var forms=dex.FilterForms();
        var alternate=forms.Single(g=>g.Species.Number==2).Items;
        var genders=forms.Single(g=>g.Species.Number==4).Items;

        Assert.Equal(new[]{DexState.Collected,DexState.Unregistered},alternate.Select(i=>i.State));
        Assert.Equal(new[]{DexState.Complete,DexState.Unregistered},genders.Select(i=>i.State));
        Assert.Equal(0,Assert.Single(dex.FilterForms(ownership:Ownership.Owned)
            .Single(g=>g.Species.Number==2).Items).Entry.Form!.Index);
        Assert.Equal(new[]{1},dex.FilterForms(ownership:Ownership.Missing)
            .Single(g=>g.Species.Number==2).Items.Select(i=>i.Entry.Form!.Index));
    }

    [Fact]
    public void DisplayFilteringDoesNotChangeAuthoritativeCounts()
    {
        var species=Species(2,new SpeciesForm(0,"Standard",null),new SpeciesForm(1,"Regional","regional"));
        var gendered=Species(4,new SpeciesForm(0,"Standard",null,true));
        Specimen[] specimens=[
            new(2,null,false,"Base","Bank"),
            new(4,null,false,"Male","Save",Gender:"Male")];
        var dex=new LivingDex([species,gendered],specimens,DexMode.Forms);
        var overall=dex.Overall;
        var progress=dex.Progress;

        foreach(var ownership in Enum.GetValues<Ownership>())
            dex.FilterForms(generation:1,ownership:ownership);

        Assert.Equal(new DexProgress(0,2,3,0,1,2),overall);
        Assert.Equal(overall,dex.Overall);
        Assert.Equal(progress,dex.Progress);
    }

    [Fact]
    public void PkhexMetadataDistinguishesGenderArtworkAndBattleOnlyFormsStayExcluded()
    {
        var species=new PkhexEngine().SpeciesList;
        Assert.True(species.Single(s=>s.Number==25).Forms[0].HasDistinctGenderAppearance);
        Assert.False(species.Single(s=>s.Number==1).Forms[0].HasDistinctGenderAppearance);
        Assert.False(species.Single(s=>s.Number==150).Forms[0].HasDistinctGenderAppearance);

        var mewtwo=new LivingDex(species,[],DexMode.Forms).FilterForms();
        Assert.DoesNotContain(mewtwo,g=>g.Species.Number==150);
        Assert.DoesNotContain(species.Single(s=>s.Number==150).Forms,f=>f.Name.Contains("Mega"));
    }
}

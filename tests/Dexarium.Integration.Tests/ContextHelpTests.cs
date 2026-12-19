using Dexarium.Completion;
using Dexarium.Domain;
using Dexarium.Presentation;

public class ContextHelpTests
{
    [Fact]
    public void EveryTopicHasAnAccessibleTitleAndShortDefinition()
    {
        var titles=new HashSet<string>();
        foreach(var topic in Enum.GetValues<HelpTopic>())
        {
            var (title,text)=Glossary.Get(topic);
            Assert.False(string.IsNullOrWhiteSpace(title));
            Assert.True(titles.Add(title));
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.InRange(text.Length,1,240);
        }
    }

    [Fact]
    public void RegistrationSurvivesLossOfTheLastLiveCopyButTheStarDoesNot()
    {
        NationalSpecies[] catalog=[new(1,"Bulbasaur",1,[new(0,"Standard",null)])];
        Registration[] caught=[new(1,Guid.NewGuid(),"Red","RED","red.sav")];
        Specimen[] copy=[new(1,null,false,"BUD","Bank")];
        var current=new LivingDex(catalog,copy,DexMode.National,caught);
        Assert.Single(current.Filter(ownership:Ownership.Living));
        var historical=new LivingDex(catalog,[],DexMode.National,caught);
        Assert.Equal(DexState.Registered,Assert.Single(historical.Filter(ownership:Ownership.Missing)).State);
        Assert.Empty(historical.Filter(ownership:Ownership.Living));
        Assert.Equal(0,historical.Overall.Complete);
        Assert.Equal(0,historical.Overall.Owned);
        Assert.Equal(1,historical.Overall.Registered);
        Assert.Equal(0,new LivingDex(catalog,copy,DexMode.Shiny,caught).Overall.Complete);
    }
}

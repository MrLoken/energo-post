using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Registry;
using Xunit;
namespace Energo.Domain.Tests;
public sealed class BranchExtensionTests
{
    [Fact]
    public void Existing_branch_adopts_optional_fields_and_retains_typed_false_and_decimal_values()
    {
        var actor=Guid.NewGuid();var at=DateTimeOffset.UtcNow;var type=Guid.NewGuid();var flag=Guid.NewGuid();var number=Guid.NewGuid();
        var branch=new Branch(Guid.NewGuid(),"123456","Branch",new("123456","Region","City","Street","1"),Guid.NewGuid(),1,new(at,null),new(Guid.NewGuid(),100,"UTC",[]),[]);
        var schema=new EntitySchema(Guid.NewGuid(),type,1,"Fields",[new(flag,"Flag",FieldKind.Boolean,nullable:true),new(number,"Number",FieldKind.Number,nullable:true)]);schema.Publish(new(actor,at,1,"Publish"));
        branch.AdoptExtensionSchema(schema,new(actor,at,1,"Adopt"));Assert.Equal(schema.Id,branch.SchemaId);
        var fields=schema.Validate(new Dictionary<Guid,FieldValue>{{flag,new BooleanValue(false)},{number,new NumberValue(12.5m)}},true);
        branch.Update(branch.Name,branch.Address,branch.TypeId,[],[],[],new(actor,at,branch.Version,"Update"),1,fields);
        Assert.False(Assert.IsType<BooleanValue>(branch.Fields[flag]).Value);Assert.Equal(12.5m,Assert.IsType<NumberValue>(branch.Fields[number]).Value);
        var restored=Branch.Restore(branch.CaptureState());Assert.Equal(schema.Id,restored.SchemaId);Assert.Equal(branch.Fields[number],restored.Fields[number]);
    }
}

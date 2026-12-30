namespace ParadoxHelper.Eu5.Tests.Developer;

public sealed class SaveShapeTests
{
    private const string Reference = """
        SAV0300000000000000000000000000
        metadata={
        	version="1.4.10"
        }
        market_manager={
        	database={
        		3={
        			goods={
        				fur={
        					price=1.5
        				}
        			}
        		}
        	}
        }
        war_manager={
        	database={
        		1={
        			war_name={
        				name="NORMAL_WAR_NAME"
        			}
        		}
        		2={
        			war_name=SCALIGER_WAR_NAME
        		}
        	}
        }
        """;

    [Fact]
    public void Other_ids_data_keys_war_name_shape_and_extra_data_match()
    {
        const string actual = """
            SAV03000c4a79b90004dcb800000000
            metadata={
            	version="1.4.7"
            	extra=1
            }
            market_manager={
            	database={
            		77=none
            		120={
            			goods={
            				grain={
            					price=2
            					history={ 1 2 }
            				}
            			}
            		}
            	}
            }
            war_manager={
            	database={
            		9={
            			war_name={
            				name="FATE_OF_TLEMCEN"
            				bases={ First={ name="MOR" } }
            			}
            		}
            	}
            }
            population={ 1 2 3 }
            """;

        Assert.Empty(Compare(Reference, actual, []));
    }

    [Fact]
    public void Missing_field_and_changed_kind_fail_unless_optional()
    {
        const string actual = """
            SAV0300000000000000000000000000
            metadata={
            	version={ major=1 }
            }
            market_manager={
            	database={
            		3={
            			goods={
            				fur={
            					supply=2
            				}
            			}
            		}
            	}
            }
            war_manager={
            	database={
            		1=none
            	}
            }
            """;

        Assert.Equal(
            [
                "metadata/version is a block, reference has a scalar",
                "missing market_manager/database/#/goods/*/price",
                "missing war_manager/database/#",
            ],
            Compare(Reference, actual, []));
        Assert.Equal(
            ["metadata/version is a block, reference has a scalar", "missing market_manager/database/#/goods/*/price"],
            Compare(Reference, actual, ["war_manager/database/#"]));
    }

    private static List<string> Compare(string reference, string actual, HashSet<string> optional)
    {
        var shape = SaveShape.Read(new StringReader(reference));
        return SaveShape.Compare(shape, SaveShape.Read(new StringReader(actual), shape), optional);
    }
}
